using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking.Reconciliation;

// Revisar ingresos: la foto de la página (candidatos, alias, cuotas
// mensuales) y las acciones que antes vivían en la página Razor. El GET es
// solo lectura: los meses que falten se enseñan como cuota virtual y se
// crean al confirmar.
public sealed class ReconciliationReviewService(
    AsociaDbContext db,
    IPaymentMatcher matcher,
    MatchingWeights weights,
    IPaymentReconciliationService reconciliation,
    IRecurringFeeService recurring,
    TimeProvider time) : IReconciliationReviewService
{
    public async Task<ReconcileList?> LoadAsync(
        int? accountId, int page, CancellationToken ct = default)
    {
        var state = await BuildAsync(accountId, page, ct);
        return state?.ToPage();
    }

    public async Task<MemberSearchResult?> SearchMembersAsync(
        int? accountId,
        int page,
        int transactionId,
        string? query,
        CancellationToken ct = default)
    {
        var state = await BuildAsync(accountId, page, ct);
        if (state is null)
        {
            return null;
        }

        // Los socios anonimizados no aparecen en el buscador manual: ya no
        // tienen nombre ni datos con los que reconocerlos (el contexto ya los
        // filtra). Si el movimiento no está en la página visible se busca
        // igualmente, con la fecha de hoy y sin importe, como antes.
        var picked = state.Rows
            .FirstOrDefault(r => r.Transaction.Id == transactionId)?.Transaction;
        var matches = ManualSearch(state.Candidates, query, state.Aliases).Take(8).ToList();
        var members = matches
            .Select(m => BuildManual(m, state, picked))
            .ToList();

        return new MemberSearchResult(
            state.ToPage(),
            transactionId,
            picked is not null,
            members);
    }

    // El mes que falte y la confirmación del pago van en la misma
    // transacción: si la confirmación falla (por ejemplo, por un exceso sin
    // autorizar), no queda ningún cargo creado a medias.
    public Task ConfirmAsync(ReconcileConfirmCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return TransactAsync(async token =>
        {
            var chargeIds = await ResolveChargeIdsAsync(command, token);
            await reconciliation.ConfirmAsync(
                command.TransactionId,
                command.MemberId,
                chargeIds,
                command.LearnAlias,
                command.ReviewerMemberId,
                command.AllowOverpayment,
                token);
            return true;
        }, ct);
    }

    public async Task<ReconcileDone?> GetDoneAsync(int transactionId, CancellationToken ct = default)
    {
        var transaction = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.Id == transactionId)
            .Select(t => new { t.Status })
            .FirstOrDefaultAsync(ct);
        if (transaction is null)
        {
            return null;
        }

        string? memberName = null;
        List<string> concepts = [];
        if (transaction.Status == BankTransactionStatus.Matched)
        {
            var payments = await db.FeePayments
                .AsNoTracking()
                .Where(p => p.BankTransactionId == transactionId)
                .OrderBy(p => p.Id)
                .Select(p => new { p.FeeCharge!.MemberId, p.FeeCharge.Concept })
                .ToListAsync(ct);

            var memberId = payments
                .Select(p => (int?)p.MemberId)
                .FirstOrDefault(m => m.HasValue);
            if (memberId.HasValue)
            {
                var member = await db.Members
                    .AsNoTracking()
                    .Where(m => m.Id == memberId.Value)
                    .Select(m => new { m.FirstName, m.LastName })
                    .FirstOrDefaultAsync(ct);
                memberName = member is null
                    ? null
                    : $"{member.FirstName} {member.LastName}".Trim();
            }

            concepts = payments
                .Select(p => p.Concept)
                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct()
                .ToList();
        }

        return new ReconcileDone(transaction.Status, memberName, concepts);
    }

    // Ordena los cargos para confirmar: con cuota mensual, el mes elegido (o
    // el sugerido) más su reparto; sin ella, los indicados a mano.
    private async Task<IReadOnlyList<int>> ResolveChargeIdsAsync(
        ReconcileConfirmCommand command, CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.Id == command.TransactionId)
            .Select(t => new { t.BookingDate, t.Amount })
            .FirstOrDefaultAsync(ct);
        if (transaction is null)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotFound,
                $"No existe el movimiento {command.TransactionId}.");
        }

        var explicitIds = command.ChargeIds
            .Concat(command.ExtraChargeIds)
            .Distinct()
            .ToList();
        if (!await HasValidMonthlyFeeAsync(command.MemberId, ct))
        {
            if (explicitIds.Count == 0)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.NoChargesGiven,
                    "El socio no tiene cuota mensual asignada.");
            }

            return explicitIds;
        }

        var month = command.ChosenMonth is { } chosen
            ? new DateOnly(chosen.Year, chosen.Month, 1)
            : (await recurring.SuggestMonthAsync(
                command.MemberId, transaction.BookingDate, transaction.Amount, ct)).PeriodStart;

        var order = (await recurring.OrderChargesForAmountAsync(
            command.MemberId, month, transaction.Amount, ct)).ToList();
        order.AddRange(explicitIds.Where(id => !order.Contains(id)));
        return order;
    }

    private async Task<bool> HasValidMonthlyFeeAsync(int memberId, CancellationToken ct)
    {
        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.RecurringFeeType)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        return member?.RecurringFeeType is { IsActive: true, Period: FeePeriod.Monthly };
    }

    // Foto de la petición, igual que la que cargaba la página, pero solo
    // lectura: generar los meses es cosa del POST de cuotas, no de este GET.
    private async Task<ReviewState?> BuildAsync(
        int? accountId, int page, CancellationToken ct)
    {
        var today = await LocalTodayAsync(ct);

        var accounts = await LoadAccountsAsync(ct);
        var selected = accountId ?? accounts.FirstOrDefault()?.Id;
        if (selected is null)
        {
            return null;
        }

        var totalPending = await db.BankTransactions
            .Where(t => t.BankAccountId == selected
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .CountAsync(ct);
        var pageCount = Math.Max(1, (totalPending + ReconcileRules.PageSize - 1) / ReconcileRules.PageSize);
        var pageNumber = Math.Min(Math.Max(1, page), pageCount);

        // Los socios anonimizados no aparecen en el buscador manual: ya no
        // tienen nombre ni datos con los que reconocerlos.
        var anonymizedIds = await db.Members
            .AsNoTracking()
            .Where(m => m.AnonymizedAtUtc != null)
            .Select(m => m.Id)
            .ToListAsync(ct);
        var candidates = (await ReconciliationCandidates.LoadAsync(db, today, ct))
            .Where(c => !anonymizedIds.Contains(c.MemberId))
            .ToList();
        var aliases = await LoadMemberAliasesAsync(ct);
        var monthly = await LoadMonthlySnapshotAsync(ct);

        // Un socio con cuota mensual y nada pendiente no tiene cargos que
        // enseñar al emparejador, pero su mes actual es una cuota virtual:
        // se añade solo para puntuar (ChargeId 0) y la fila sigue
        // proponiendo el mes calculado con la foto de la petición.
        candidates = candidates
            .Select(c => WithVirtualMonthlyCharge(c, monthly, today))
            .ToList();
        var byMember = candidates.ToDictionary(c => c.MemberId);

        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == selected
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        // La sugerencia del emparejador es pura y segura para hilos: se
        // calcula en paralelo para todos los pendientes (para el contador de
        // la masiva, que actúa sobre el total) y solo se construyen filas
        // para la página visible. El índice previo evita puntuar a todos los
        // socios con cada ingreso.
        var candidateList = byMember.Values.ToList();
        var index = new CandidateIndex(candidateList);
        var matched = new (List<PaymentSuggestion> Suggestions, bool Ambiguous)[transactions.Count];
        Parallel.For(0, transactions.Count, i =>
        {
            var hits = index.HitsFor(transactions[i]);
            var suggestions = hits.Count == 0
                ? new List<PaymentSuggestion>()
                : matcher.Suggest(transactions[i], hits).ToList();
            var top = suggestions.Take(2).ToList();
            var ambiguous = top.Count == 0
                || !BulkConfirmationRules.IsDecisive(
                    top[0],
                    top.Count > 1 ? top[1] : null,
                    weights);
            matched[i] = (suggestions, ambiguous);
        });

        var planned = new List<(BankTransaction Transaction, List<PaymentSuggestion> Suggestions, bool Ambiguous)>(transactions.Count);
        var confirmable = 0;
        for (var i = 0; i < transactions.Count; i++)
        {
            var (suggestions, ambiguous) = matched[i];
            planned.Add((transactions[i], suggestions, ambiguous));
            if (!ambiguous && suggestions.Count > 0
                && suggestions[0].Score >= ReconcileRules.DefaultMinScore)
            {
                confirmable++;
            }
        }

        var rows = planned
            .Skip((pageNumber - 1) * ReconcileRules.PageSize)
            .Take(ReconcileRules.PageSize)
            .Select(p => BuildRow(p.Transaction, p.Suggestions, p.Ambiguous, byMember, monthly, aliases))
            .ToList();

        return new ReviewState(
            accounts, selected.Value, totalPending, pageNumber, pageCount, confirmable,
            rows, candidates, aliases, monthly, today);
    }

    private async Task<List<BankAccountSummary>> LoadAccountsAsync(CancellationToken ct)
    {
        var accounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .Select(a => new { a.Id, a.DisplayName, a.Iban })
            .ToListAsync(ct);

        return accounts
            .Select(a => new BankAccountSummary(a.Id, a.DisplayName, BankAccountDisplay.MaskIban(a.Iban)))
            .ToList();
    }

    private ReconcileRow BuildRow(
        BankTransaction transaction,
        List<PaymentSuggestion> suggestions,
        bool ambiguous,
        Dictionary<int, PaymentCandidate> byMember,
        Dictionary<int, MemberMonthlyData> monthly,
        Dictionary<int, string?> aliases)
    {
        var rows = suggestions
            .Select(s => BuildSuggestion(s, transaction, byMember[s.MemberId], monthly, aliases))
            .ToList();

        return new ReconcileRow(
            new BankMovementSummary(
                transaction.Id,
                transaction.BookingDate,
                transaction.Movement,
                transaction.Details,
                transaction.Amount),
            rows,
            ambiguous);
    }

    private ReconcileSuggestion BuildSuggestion(
        PaymentSuggestion suggestion,
        BankTransaction transaction,
        PaymentCandidate candidate,
        Dictionary<int, MemberMonthlyData> monthly,
        Dictionary<int, string?> aliases)
    {
        aliases.TryGetValue(suggestion.MemberId, out var alias);
        var memberName = $"{candidate.FirstName} {candidate.LastName}".Trim();
        var confidence = Confidence(suggestion.Score);

        if (!monthly.TryGetValue(suggestion.MemberId, out var data))
        {
            var charges = suggestion.FeeChargeIds
                .Select(id => candidate.PendingCharges.FirstOrDefault(c => c.ChargeId == id))
                .Where(c => c is not null)
                .Select(c => new ReconcileDebtOption(c!.ChargeId, c.Concept, c.PendingAmount))
                .ToList();
            return new ReconcileSuggestion(
                suggestion.MemberId,
                memberName,
                candidate.MemberNumber,
                string.IsNullOrWhiteSpace(alias) ? null : alias,
                suggestion.FeeChargeIds,
                suggestion.Score,
                suggestion.Reasons,
                confidence,
                charges,
                HasMonthlyFee: false,
                MonthChoices: [],
                CoveredMonths: [],
                ExtraCharges: []);
        }

        // Con cuota mensual, la sugerencia propone el mes calculado en
        // memoria con la foto de la petición (sin escribir en la base de
        // datos): si el mes aún no tiene cargo se enseña igual y el cargo se
        // crea al confirmar.
        var planned = RecurringFeePlanner.Suggest(
            transaction.BookingDate,
            data.EarlyPaymentDays,
            data.MonthlyPending,
            data.CurrentAmount,
            transaction.Amount);
        var payments = RecurringFeePlanner.PlanPayments(
            planned.PeriodStart, transaction.Amount, data.MonthlyPending, data.CurrentAmount);
        var options = RecurringFeePlanner.Options(
            data.MonthlyPending,
            data.CurrentAmount,
            transaction.BookingDate,
            data.EarlyPaymentDays,
            data.JoinedOn,
            transaction.Amount);

        var byMonth = data.MonthlyPending.ToDictionary(c => c.PeriodStart);
        var display = payments
            .Select(p => byMonth.TryGetValue(p.PeriodStart, out var c)
                // ChargeId 0 = mes aún sin cargo: la vista solo usa concepto
                // y pendiente, y el formulario envía el mes, no el cargo.
                ? new ReconcileDebtOption(c.ChargeId ?? 0, RecurringFeeCalendar.ToConcept(c.PeriodStart), c.Pending)
                : new ReconcileDebtOption(0, RecurringFeeCalendar.ToConcept(p.PeriodStart), data.CurrentAmount))
            .ToList();
        var covered = payments
            .Select(p => p.PeriodStart)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        var extras = data.Extras
            .Select(c => new ReconcileDebtOption(c.ChargeId, c.Concept, c.Pending))
            .ToList();

        return new ReconcileSuggestion(
            suggestion.MemberId,
            memberName,
            candidate.MemberNumber,
            string.IsNullOrWhiteSpace(alias) ? null : alias,
            suggestion.FeeChargeIds,
            suggestion.Score,
            suggestion.Reasons,
            confidence,
            display,
            HasMonthlyFee: true,
            MonthChoices: options
                .Select(o => new ReconcileMonthChoice(
                    o.PeriodStart,
                    o.ChargeId,
                    o.Amount,
                    o.Pending,
                    o.Exists,
                    Suggested: o.PeriodStart == planned.PeriodStart,
                    IsPaid: o.Exists && o.Pending <= 0))
                .ToList(),
            CoveredMonths: covered,
            ExtraCharges: extras,
            SuggestedMonth: planned.PeriodStart);
    }

    // Foto de cuotas mensuales cargada una vez por petición: datos del tipo e
    // importe vigente más todos los cargos no anulados (con sus pagos) de los
    // socios con cuota mensual válida. Todo lo demás se calcula en memoria
    // sin más consultas ni escrituras. Son dos consultas proyectadas (sin
    // tracking ni Include), no una por socio.
    private async Task<Dictionary<int, MemberMonthlyData>> LoadMonthlySnapshotAsync(CancellationToken ct)
    {
        var feeRows = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.RecurringFeeTypeId != null && m.RecurringFeeType != null
                && m.RecurringFeeType.IsActive && m.RecurringFeeType.Period == FeePeriod.Monthly)
            .Select(m => new
            {
                m.Id,
                FeeTypeId = m.RecurringFeeTypeId!.Value,
                m.RecurringFeeType!.EarlyPaymentDays,
                CurrentAmount = m.RecurringFeeAmount ?? m.RecurringFeeType.DefaultAmount,
                m.JoinedOn,
            })
            .ToListAsync(ct);

        var fees = feeRows.ToDictionary(
            r => r.Id,
            r => new MemberFeeData(r.FeeTypeId, r.EarlyPaymentDays, r.CurrentAmount, r.JoinedOn));

        var chargesByMember = new Dictionary<int, List<SnapshotCharge>>();
        if (fees.Count > 0)
        {
            var ids = fees.Keys.ToList();
            var chargeRows = await db.FeeCharges
                .AsNoTracking()
                .Where(c => ids.Contains(c.MemberId) && c.CancelledAtUtc == null)
                .Select(c => new
                {
                    c.MemberId,
                    c.Id,
                    c.FeeTypeId,
                    c.PeriodStart,
                    c.Concept,
                    c.Amount,
                    Paid = c.Payments.Sum(p => (decimal?)p.Amount) ?? 0,
                })
                .ToListAsync(ct);
            foreach (var row in chargeRows)
            {
                if (!chargesByMember.TryGetValue(row.MemberId, out var list))
                {
                    list = [];
                    chargesByMember[row.MemberId] = list;
                }

                list.Add(new SnapshotCharge(row.Id, row.FeeTypeId, row.PeriodStart, row.Concept, row.Amount, row.Paid));
            }
        }

        var result = new Dictionary<int, MemberMonthlyData>();
        foreach (var (memberId, fee) in fees)
        {
            chargesByMember.TryGetValue(memberId, out var charges);
            charges ??= [];
            var monthly = new List<MonthlyChargeInput>();
            var extras = new List<ExtraChargeView>();
            foreach (var charge in charges)
            {
                var pending = charge.Amount - charge.Paid;
                if (charge.FeeTypeId == fee.FeeTypeId && charge.PeriodStart.HasValue)
                {
                    // Se incluyen también los pagados (Pending 0) para
                    // mostrarlos deshabilitados en el desplegable.
                    monthly.Add(new MonthlyChargeInput(charge.PeriodStart.Value, charge.ChargeId, charge.Amount, pending));
                }
                else
                {
                    if (pending <= 0)
                    {
                        continue;
                    }

                    extras.Add(new ExtraChargeView(charge.ChargeId, charge.FeeTypeId, charge.Concept, pending));
                }
            }

            result[memberId] = new MemberMonthlyData(
                fee.FeeTypeId, fee.EarlyPaymentDays, fee.CurrentAmount, fee.JoinedOn, monthly, extras);
        }

        return result;
    }

    // El mes virtual no se escribe: solo da al emparejador un pendiente con
    // el importe vigente para que pueda proponer al socio. El mes real lo
    // calcula BuildSuggestion con la fecha del movimiento.
    private static PaymentCandidate WithVirtualMonthlyCharge(
        PaymentCandidate candidate,
        Dictionary<int, MemberMonthlyData> monthly,
        DateOnly today)
    {
        if (candidate.PendingCharges.Count > 0
            || !monthly.TryGetValue(candidate.MemberId, out var data))
        {
            return candidate;
        }

        var month = RecurringFeeCalendar.FirstOfMonth(today);
        return candidate with
        {
            PendingCharges =
            [
                new CandidateCharge(
                    ChargeId: 0,
                    RecurringFeeCalendar.ToConcept(month),
                    data.CurrentAmount,
                    month),
            ],
        };
    }

    private ReconcileMemberOption BuildManual(
        ManualMatch match, ReviewState state, BankMovementSummary? transaction)
    {
        var bookingDate = transaction?.BookingDate ?? state.Today;
        var amount = transaction?.Amount;

        if (!state.Monthly.TryGetValue(match.Candidate.MemberId, out var data))
        {
            return new ReconcileMemberOption(
                match.Candidate.MemberId,
                match.Name,
                match.Candidate.MemberNumber,
                HasMonthlyFee: false,
                SuggestedMonth: null,
                MonthChoices: [],
                ExtraCharges: match.Candidate.PendingCharges
                    .Select(c => new ReconcileDebtOption(c.ChargeId, c.Concept, c.PendingAmount))
                    .ToList(),
                MemberAlias: match.Alias);
        }

        var planned = RecurringFeePlanner.Suggest(
            bookingDate, data.EarlyPaymentDays, data.MonthlyPending, data.CurrentAmount, amount);
        var options = RecurringFeePlanner.Options(
            data.MonthlyPending, data.CurrentAmount, bookingDate, data.EarlyPaymentDays, data.JoinedOn, amount);
        return new ReconcileMemberOption(
            match.Candidate.MemberId,
            match.Name,
            match.Candidate.MemberNumber,
            HasMonthlyFee: true,
            SuggestedMonth: planned.PeriodStart,
            MonthChoices: options
                .Select(o => new ReconcileMonthChoice(
                    o.PeriodStart,
                    o.ChargeId,
                    o.Amount,
                    o.Pending,
                    o.Exists,
                    Suggested: o.PeriodStart == planned.PeriodStart,
                    IsPaid: o.Exists && o.Pending <= 0))
                .ToList(),
            ExtraCharges: data.Extras
                .Select(c => new ReconcileDebtOption(c.ChargeId, c.Concept, c.Pending))
                .ToList(),
            MemberAlias: match.Alias);
    }

    // Etiqueta de seguridad de la sugerencia, con umbrales de la configuración
    // que ya existe (sin números fijos en las vistas).
    private SuggestionConfidence Confidence(double score) =>
        score >= ReconcileRules.DefaultMinScore ? SuggestionConfidence.High
        : score >= weights.NameThreshold ? SuggestionConfidence.Medium
        : SuggestionConfidence.Low;

    // El alias del socio es solo informativo: se carga aparte para no tocar el
    // emparejador ni su puntuación.
    private async Task<Dictionary<int, string?>> LoadMemberAliasesAsync(CancellationToken ct) =>
        await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .ToDictionaryAsync(m => m.Id, m => m.Alias, ct);

    private static List<ManualMatch> ManualSearch(
        List<PaymentCandidate> candidates,
        string? query,
        IReadOnlyDictionary<int, string?> aliases)
    {
        var clean = (query ?? "").Trim();
        if (clean.Length == 0)
        {
            return [];
        }

        var tokens = PayerTextNormalizer.SignificantTokens(clean);
        return candidates
            .Where(c =>
            {
                if (int.TryParse(clean, out var number) && c.MemberNumber == number)
                {
                    return true;
                }

                aliases.TryGetValue(c.MemberId, out var alias);
                if (!string.IsNullOrWhiteSpace(alias)
                    && alias.Contains(clean, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(alias) && tokens.Count > 0)
                {
                    var aliasTokens = PayerTextNormalizer.Tokenize(alias);
                    if (aliasTokens.Count > 0 && tokens.All(t =>
                        aliasTokens.Any(n => string.Equals(n, t, StringComparison.Ordinal)
                            || (n.Length >= 5 && t.Length >= 5
                                && PayerTextNormalizer.EditDistanceCapped(n, t, 1) <= 1))))
                    {
                        return true;
                    }
                }

                var name = PayerTextNormalizer.Tokenize(c.FirstName + " " + c.LastName);
                return tokens.Count > 0 && tokens.All(t =>
                    name.Any(n => string.Equals(n, t, StringComparison.Ordinal)
                        || (n.Length >= 5 && t.Length >= 5
                            && PayerTextNormalizer.EditDistanceCapped(n, t, 1) <= 1)));
            })
            .Select(c =>
            {
                aliases.TryGetValue(c.MemberId, out var alias);
                var cleanAlias = string.IsNullOrWhiteSpace(alias) ? null : alias;
                return new ManualMatch(
                    c,
                    $"{c.FirstName} {c.LastName}".Trim(),
                    cleanAlias);
            })
            .ToList();
    }

    // La fecha de negocio va en la zona horaria de la asociación (la misma
    // fila que usa el resto de la app), sin escribirla: esta llamada puede
    // correr dentro de una transacción abierta. Los instantes de auditoría
    // siguen en UTC.
    private async Task<DateOnly> LocalTodayAsync(CancellationToken ct)
    {
        var timeZoneId = await db.AssociationSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.TimeZoneId)
            .FirstOrDefaultAsync(ct) ?? "Europe/Madrid";
        var zone = AssociationTimeZone.Resolve(timeZoneId);
        var utc = DateTime.SpecifyKind(time.GetUtcNow().UtcDateTime, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
    }

    private async Task<T> TransactAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await work(ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private sealed record SnapshotCharge(
        int ChargeId, int FeeTypeId, DateOnly? PeriodStart, string Concept, decimal Amount, decimal Paid);

    private sealed record MemberFeeData(int FeeTypeId, int EarlyPaymentDays, decimal CurrentAmount, DateOnly JoinedOn);

    private sealed record MemberMonthlyData(
        int FeeTypeId,
        int EarlyPaymentDays,
        decimal CurrentAmount,
        DateOnly JoinedOn,
        List<MonthlyChargeInput> MonthlyPending,
        List<ExtraChargeView> Extras);

    private sealed record ExtraChargeView(int ChargeId, int FeeTypeId, string Concept, decimal Pending);

    private sealed record ManualMatch(PaymentCandidate Candidate, string Name, string? Alias);

    private sealed record ReviewState(
        List<BankAccountSummary> Accounts,
        int AccountId,
        int TotalPending,
        int PageNumber,
        int PageCount,
        int ConfirmableCount,
        List<ReconcileRow> Rows,
        List<PaymentCandidate> Candidates,
        Dictionary<int, string?> Aliases,
        Dictionary<int, MemberMonthlyData> Monthly,
        DateOnly Today)
    {
        public ReconcileList ToPage() => new(
            Accounts, AccountId, Rows, TotalPending, PageNumber, PageCount, ConfirmableCount);
    }

    // Índice previo de candidatos por token: evita puntuar a todos los socios
    // con cada ingreso. Solo se puntúan los que comparten algún token exacto,
    // alguna variante a una supresión o el número citado. Es un superconjunto
    // de lo que el emparejador puede proponer: sin coincidencia de este tipo
    // la identidad es 0 y no hay sugerencia. Las variantes cubren la errata
    // de distancia 1 (el emparejador exige 5+ letras en ambos lados, igual
    // que aquí); los falsos positivos solo añaden trabajo, nunca cambian el
    // resultado.
    private sealed class CandidateIndex
    {
        private readonly Dictionary<string, List<int>> _tokenIndex = new(StringComparer.Ordinal);
        private readonly Dictionary<int, int> _numberIndex = new();
        private readonly IReadOnlyList<PaymentCandidate> _ordered;

        public CandidateIndex(IReadOnlyList<PaymentCandidate> candidates)
        {
            _ordered = candidates;
            foreach (var candidate in candidates)
            {
                _numberIndex[candidate.MemberNumber] = candidate.MemberId;
                foreach (var token in CandidateTokens(candidate))
                {
                    Add(token, candidate.MemberId);
                    if (token.Length >= 5)
                    {
                        foreach (var variant in Deletions(token))
                        {
                            Add(variant, candidate.MemberId);
                        }
                    }
                }
            }
        }

        public IReadOnlyList<PaymentCandidate> HitsFor(BankTransaction transaction)
        {
            var hit = new HashSet<int>();
            foreach (var token in PayerTextNormalizer.Tokenize(transaction.Movement + " " + transaction.Details))
            {
                AddHits(token, hit);
                if (token.Length >= 5)
                {
                    foreach (var variant in Deletions(token))
                    {
                        AddHits(variant, hit);
                    }
                }

                if (token.Length is >= 1 and <= 6
                    && token.All(char.IsDigit)
                    && int.TryParse(token, out var number)
                    && _numberIndex.TryGetValue(number, out var memberId))
                {
                    hit.Add(memberId);
                }
            }

            return _ordered.Where(c => hit.Contains(c.MemberId)).ToList();
        }

        private static IEnumerable<string> CandidateTokens(PaymentCandidate candidate)
        {
            foreach (var token in PayerTextNormalizer.Tokenize(candidate.FirstName + " " + candidate.LastName))
            {
                yield return token;
            }

            foreach (var alias in candidate.Aliases)
            {
                foreach (var token in PayerTextNormalizer.Tokenize(alias))
                {
                    yield return token;
                }
            }
        }

        private void Add(string token, int memberId)
        {
            if (!_tokenIndex.TryGetValue(token, out var list))
            {
                list = [];
                _tokenIndex[token] = list;
            }

            list.Add(memberId);
        }

        private void AddHits(string token, HashSet<int> hit)
        {
            if (_tokenIndex.TryGetValue(token, out var list))
            {
                foreach (var memberId in list)
                {
                    hit.Add(memberId);
                }
            }
        }

        private static IEnumerable<string> Deletions(string token)
        {
            for (var i = 0; i < token.Length; i++)
            {
                yield return token.Remove(i, 1);
            }
        }
    }
}
