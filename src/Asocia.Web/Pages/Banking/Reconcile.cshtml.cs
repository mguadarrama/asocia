using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Pages.Fees.Charges;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Revisión de ingresos sin revisar: la app propone socio y mes, el
// tesorero confirma, corrige, asigna a mano o marca qué es. Cada fila se
// confirma con htmx sin recargar (el parcial sustituye la fila); sin
// JavaScript el formulario hace POST normal y redirige (PRG).
[Authorize(Policy = Policies.Treasury)]
public sealed class ReconcileModel(
    AsociaDbContext db,
    IPaymentMatcher matcher,
    MatchingWeights weights,
    IPaymentReconciliationService reconciliation,
    IRecurringFeeService recurring,
    ICurrentMember current,
    TimeProvider timeProvider,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    // Umbral fijo: la puntación mínima ya no se edita en la pantalla.
    public const double DefaultMinScore = 0.9;

    // Revisar ingresos muestra 25 movimientos por página (más antiguos
    // primero). La confirmación masiva actúa sobre todos los pendientes.
    public const int PageSize = 25;

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public List<PendingRow> Rows { get; private set; } = [];

    // Se mantiene para los enlaces antiguos y los tests: siempre vale el
    // umbral fijo.
    public double MinScore => DefaultMinScore;

    public int ConfirmableCount { get; private set; }

    // Total de ingresos pendientes de la cuenta (todas las páginas) y
    // página actual.
    public int TotalPending { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    // Foto cargada una vez por petición para el buscador manual: evita
    // recargar candidatos y alias después de LoadAsync.
    private List<PaymentCandidate> Candidates { get; set; } = [];

    private Dictionary<int, string?> Aliases { get; set; } = new();

    public async Task OnGetAsync(int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        await LoadAsync(accountId, page, ct);
    }

    public async Task<IActionResult> OnPostConfirmAsync(
        int transactionId,
        int? accountId,
        int? page,
        int memberId,
        int[] chargeIds,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        bool allowOverpayment,
        string? minScore,
        CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        IReadOnlyList<int> finalIds;
        try
        {
            finalIds = await ResolveChargeIdsAsync(
                transactionId, memberId, chargeIds, chosenMonth, extraChargeIds, ct);
        }
        catch (ReconciliationException ex) when (ex.Code == ReconciliationErrorCode.NoChargesGiven)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, page, memberId, chosenMonth,
                extraChargeIds, learnAlias, NoMonthlyFeeError(memberId), ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is InvalidOperationException
            || ex is KeyNotFoundException
            || ex is ArgumentException)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, page, memberId, chosenMonth,
                extraChargeIds, learnAlias, ex, ct);
        }

        try
        {
            await reconciliation.ConfirmAsync(
                transactionId, memberId, finalIds, learnAlias, reviewer.Value, allowOverpayment, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is FeeOverpaymentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, page, memberId, chosenMonth,
                extraChargeIds, learnAlias, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostNotAFeeAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await reconciliation.MarkNotAFeeAsync(transactionId, reviewer.Value, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        StatusMessage = localizer["Reconcile_NotAFeeSummary"];
        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostIgnoreAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await reconciliation.IgnoreAsync(transactionId, reviewer.Value, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            });
        }

        StatusMessage = localizer["Reconcile_IgnoredSummary"];
        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        try
        {
            await reconciliation.UndoAsync(transactionId, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, page, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            await LoadAsync(accountId, page, ct);
            var row = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (row is null)
            {
                return BadRequest();
            }

            return Partial("_ReconcileRow", row);
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId, page });
    }

    // Confirma de golpe los ingresos cuya mejor sugerencia llega al umbral
    // fijo y decide por sí sola. La masiva usa el mes de SuggestMonth para
    // los socios con cuota mensual y actúa sobre todos los pendientes, no
    // solo sobre la página visible. Siempre redirige.
    public async Task<IActionResult> OnPostConfirmAllAsync(
        int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        await LoadAsync(accountId, page, ct);
        if (AccountId is null)
        {
            return Page();
        }

        try
        {
            var result = await reconciliation.ConfirmAllAsync(
                AccountId.Value, DefaultMinScore, reviewer.Value, ct);
            StatusMessage = string.Format(
                localizer["Reconcile_ConfirmAll_Done"], result.Confirmed, result.Skipped);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is FeeOverpaymentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            ErrorMessage = string.Format(localizer["Error_Confirm_Failed"], FriendlyConfirmError(ex));
        }

        return RedirectToPage("/Banking/Reconcile", new { accountId = AccountId, page = PageNumber });
    }

    // Buscador de socios para asignar a mano. Con htmx devuelve solo los
    // resultados; sin la cabecera HX-Request renderiza la página completa
    // con los resultados y el mes de esa fila (también sin JS).
    public async Task<IActionResult> OnGetSearchMembersAsync(
        int assign, string? q, int? accountId, int? page, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        await LoadAsync(accountId, page, ct);

        var matches = ManualSearch(Candidates, q, Aliases).Take(8).ToList();
        var picked = Rows.FirstOrDefault(r => r.Transaction.Id == assign)?.Transaction;
        var booking = picked?.BookingDate
            ?? DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var manual = matches
            .Select(m => BuildManual(m, booking, picked?.Amount))
            .ToList();

        var picker = new MemberPicker(assign, manual, AccountId, PageNumber, DefaultMinScore);

        if (IsHtmx())
        {
            return Partial("_MemberPicker", picker);
        }

        var row = Rows.FirstOrDefault(r => r.Transaction.Id == assign);
        if (row is null)
        {
            return NotFound();
        }

        Rows[Rows.IndexOf(row)] = row with { Picker = picker };
        return Page();
    }

    public string FormatScore(double score) =>
        string.Format(localizer["Reconcile_Score"], score);

    // Clase de la etiqueta de seguridad para la vista: la correspondencia
    // entre clave y color vive aquí, no en números dentro del marcado.
    public static string ConfidenceBadgeClass(string confidenceKey) =>
        confidenceKey == "Reconcile_Confidence_High" ? "ok"
        : confidenceKey == "Reconcile_Confidence_Medium" ? "info"
        : "warn";

    public string ReasonLabel(MatchReason reason) => localizer[$"Reason_{reason}"];

    private async Task LoadAsync(int? accountId, int? page, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // La única escritura del GET: generar los meses que falten, una vez
        // por petición. A partir de aquí todo es lectura.
        await recurring.EnsureChargesAsync(today, ct);

        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(ct);
        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;

        if (AccountId is null)
        {
            return;
        }

        TotalPending = await db.BankTransactions
            .Where(t => t.BankAccountId == AccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .CountAsync(ct);
        PageCount = Math.Max(1, (TotalPending + PageSize - 1) / PageSize);
        PageNumber = Math.Min(Math.Max(1, page ?? 1), PageCount);

        // Los socios anonimizados no aparecen en el buscador manual: ya no
        // tienen nombre ni datos con los que reconocerlos.
        var anonymizedIds = await db.Members
            .AsNoTracking()
            .Where(m => m.AnonymizedAtUtc != null)
            .Select(m => m.Id)
            .ToListAsync(ct);
        Candidates = (await ReconciliationCandidates.LoadAsync(db, today, ct))
            .Where(c => !anonymizedIds.Contains(c.MemberId))
            .ToList();
        var byMember = Candidates.ToDictionary(c => c.MemberId);
        Aliases = await LoadMemberAliasesAsync(ct);
        MonthlySnapshot = await LoadMonthlySnapshotAsync(ct);

        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == AccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        // La sugerencia del emparejador es pura y segura para hilos: se
        // calcula en paralelo para todos los pendientes (para el contador
        // de la masiva, que actúa sobre el total) y solo se construyen
        // filas para la página visible. El índice previo evita puntuar a
        // todos los socios con cada ingreso.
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
        ConfirmableCount = 0;
        for (var i = 0; i < transactions.Count; i++)
        {
            var (suggestions, ambiguous) = matched[i];
            planned.Add((transactions[i], suggestions, ambiguous));
            if (!ambiguous && suggestions.Count > 0
                && suggestions[0].Score >= DefaultMinScore)
            {
                ConfirmableCount++;
            }
        }

        Rows = planned
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .Select(p => BuildRow(p.Transaction, p.Suggestions, p.Ambiguous, byMember, today))
            .ToList();
    }

    private PendingRow BuildRow(
        BankTransaction transaction,
        List<PaymentSuggestion> suggestions,
        bool ambiguous,
        Dictionary<int, PaymentCandidate> byMember,
        DateOnly today)
    {
        var monthly = MonthlySnapshot ?? new Dictionary<int, MemberMonthlyData>();
        var rows = suggestions
            .Select(s => BuildSuggestion(s, transaction, byMember[s.MemberId], monthly, today))
            .ToList();

        return new PendingRow(transaction, rows, AccountId, PageNumber, DefaultMinScore, Ambiguous: ambiguous);
    }

    private SuggestionRow BuildSuggestion(
        PaymentSuggestion suggestion,
        BankTransaction transaction,
        PaymentCandidate candidate,
        Dictionary<int, MemberMonthlyData> monthly,
        DateOnly today)
    {
        Aliases.TryGetValue(suggestion.MemberId, out var alias);
        var memberName = $"{candidate.FirstName} {candidate.LastName}".Trim();
        var confidence = ConfidenceKey(suggestion.Score);

        if (!monthly.TryGetValue(suggestion.MemberId, out var data))
        {
            var charges = suggestion.FeeChargeIds
                .Select(id => candidate.PendingCharges.FirstOrDefault(c => c.ChargeId == id))
                .Where(c => c is not null)
                .Select(c => new DebtOption(c!.ChargeId, c.Concept, c.PendingAmount))
                .ToList();
            return new SuggestionRow(
                suggestion,
                memberName,
                candidate.MemberNumber,
                charges,
                string.IsNullOrWhiteSpace(alias) ? null : alias,
                confidence);
        }

        // Con cuota mensual, la sugerencia propone el mes calculado en
        // memoria con la foto de la petición (sin escribir en la base de
        // datos): si el mes aún no tiene cargo se enseña igual y el cargo
        // se crea al confirmar.
        var planned = RecurringFeePlanner.Suggest(
            transaction.BookingDate, data.EarlyPaymentDays, data.MonthlyPending, data.CurrentAmount, transaction.Amount);
        var payments = RecurringFeePlanner.PlanPayments(
            planned.PeriodStart, transaction.Amount, data.MonthlyPending, data.CurrentAmount);
        var options = RecurringFeePlanner.Options(
            data.MonthlyPending, data.CurrentAmount, transaction.BookingDate, data.EarlyPaymentDays, data.JoinedOn,
            transaction.Amount);

        var byMonth = data.MonthlyPending.ToDictionary(c => c.PeriodStart);
        var display = payments
            .Select(p => byMonth.TryGetValue(p.PeriodStart, out var c)
                // ChargeId 0 = mes aún sin cargo: la vista solo usa concepto
                // y pendiente, y el formulario envía el mes, no el cargo.
                ? new DebtOption(c.ChargeId ?? 0, RecurringFeeCalendar.ToConcept(c.PeriodStart), c.Pending)
                : new DebtOption(0, RecurringFeeCalendar.ToConcept(p.PeriodStart), data.CurrentAmount))
            .ToList();
        var covered = payments
            .Select(p => p.PeriodStart)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        var extras = data.Extras
            .Select(c => new DebtOption(c.ChargeId, c.Concept, c.Pending))
            .ToList();

        return new SuggestionRow(
            suggestion,
            memberName,
            candidate.MemberNumber,
            display,
            string.IsNullOrWhiteSpace(alias) ? null : alias,
            confidence,
            HasMonthlyFee: true,
            SuggestedMonth: planned.PeriodStart)
        {
            MonthChoices = options
                .Select(o => new MonthChoice(
                    o.PeriodStart, o.ChargeId, o.Amount, o.Pending, o.Exists,
                    Suggested: o.PeriodStart == planned.PeriodStart,
                    IsPaid: o.Exists && o.Pending <= 0))
                .ToList(),
            CoveredMonths = covered,
            ExtraCharges = extras,
        };
    }

    // Foto de cuotas mensuales cargada una vez por petición: datos del tipo
    // e importe vigente más todos los cargos no anulados (con sus pagos) de
    // los socios con cuota mensual válida. Todo lo demás se calcula en
    // memoria sin más consultas ni escrituras. Son dos consultas
    // proyectadas (sin tracking ni Include), no una por socio.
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

    // Índice previo de candidatos por token: evita puntuar a todos los
    // socios con cada ingreso. Solo se puntúan los que comparten algún
    // token exacto, alguna variante a una supresión o el número citado.
    // Es un superconjunto de lo que el emparejador puede proponer: sin
    // coincidencia de este tipo la identidad es 0 y no hay sugerencia.
    // Las variantes cubren la errata de distancia 1 (el emparejador exige
    // 5+ letras en ambos lados, igual que aquí); los falsos positivos solo
    // añaden trabajo, nunca cambian el resultado.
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

    // Instantánea mensual de la petición, para el buscador manual sin más
    // consultas ni escrituras.
    private Dictionary<int, MemberMonthlyData>? MonthlySnapshot { get; set; }

    private ManualMember BuildManual(ManualMatch match, DateOnly bookingDate, decimal? amount)
    {
        if (MonthlySnapshot is null
            || !MonthlySnapshot.TryGetValue(match.Candidate.MemberId, out var data))
        {
            return new ManualMember(
                match.Candidate.MemberId,
                match.Name,
                match.Candidate.MemberNumber,
                HasMonthlyFee: false,
                SuggestedMonth: null,
                MonthChoices: [],
                ExtraCharges: match.Candidate.PendingCharges
                    .Select(c => new DebtOption(c.ChargeId, c.Concept, c.PendingAmount))
                    .ToList(),
                MemberAlias: match.Alias,
                PageNumber: PageNumber);
        }

        var planned = RecurringFeePlanner.Suggest(
            bookingDate, data.EarlyPaymentDays, data.MonthlyPending, data.CurrentAmount, amount);
        var options = RecurringFeePlanner.Options(
            data.MonthlyPending, data.CurrentAmount, bookingDate, data.EarlyPaymentDays, data.JoinedOn, amount);
        return new ManualMember(
            match.Candidate.MemberId,
            match.Name,
            match.Candidate.MemberNumber,
            HasMonthlyFee: true,
            SuggestedMonth: planned.PeriodStart,
            MonthChoices: options
                .Select(o => new MonthChoice(
                    o.PeriodStart, o.ChargeId, o.Amount, o.Pending, o.Exists,
                    Suggested: o.PeriodStart == planned.PeriodStart,
                    IsPaid: o.Exists && o.Pending <= 0))
                .ToList(),
            ExtraCharges: data.Extras
                .Select(c => new DebtOption(c.ChargeId, c.Concept, c.Pending))
                .ToList(),
            MemberAlias: match.Alias,
            PageNumber: PageNumber);
    }

    // Etiqueta de seguridad de la sugerencia, con umbrales de la
    // configuración que ya existe (sin números fijos en las vistas): a
    // partir del umbral fijo es «Muy probable» (es lo que confirmaría de
    // golpe), por encima del umbral de nombre de MatchingWeights es
    // «Probable» y si no «Dudosa».
    private string ConfidenceKey(double score) =>
        score >= DefaultMinScore ? "Reconcile_Confidence_High"
        : score >= weights.NameThreshold ? "Reconcile_Confidence_Medium"
        : "Reconcile_Confidence_Low";

    // El alias del socio es solo informativo: se carga aparte para no tocar
    // el emparejador ni su puntuación.
    private async Task<Dictionary<int, string?>> LoadMemberAliasesAsync(CancellationToken ct) =>
        await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .ToDictionaryAsync(m => m.Id, m => m.Alias, ct);

    // Ordena los cargos para confirmar: con cuota mensual, el mes elegido
    // (o el sugerido) más su reparto; sin ella, los indicados a mano.
    private async Task<IReadOnlyList<int>> ResolveChargeIdsAsync(
        int transactionId,
        int memberId,
        int[] chargeIds,
        string? chosenMonth,
        int[] extraChargeIds,
        CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct);
        if (transaction is null)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotFound,
                $"No existe el movimiento {transactionId}.");
        }

        var explicitIds = chargeIds.Concat(extraChargeIds).Distinct().ToList();
        if (!await HasValidMonthlyFeeAsync(memberId, ct))
        {
            if (explicitIds.Count == 0)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.NoChargesGiven,
                    "El socio no tiene cuota mensual asignada.");
            }

            return explicitIds;
        }

        DateOnly month;
        if (chosenMonth is not null && DateText.TryParse(chosenMonth, out var parsed))
        {
            month = new DateOnly(parsed.Year, parsed.Month, 1);
        }
        else
        {
            month = (await recurring.SuggestMonthAsync(
                memberId, transaction.BookingDate, transaction.Amount, ct)).PeriodStart;
        }

        var order = (await recurring.OrderChargesForAmountAsync(memberId, month, transaction.Amount, ct)).ToList();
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

    private ReconciliationException NoMonthlyFeeError(int memberId) =>
        new(
            ReconciliationErrorCode.NoChargesGiven,
            $"El socio {memberId} no tiene cuota mensual asignada.");

    private async Task<DoneRow> LoadDoneAsync(int transactionId, CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct);
        if (transaction is null)
        {
            return new DoneRow(transactionId, BankTransactionStatus.Unreviewed, null, []);
        }

        string? memberName = null;
        List<string> concepts = [];
        if (transaction.Status == BankTransactionStatus.Matched)
        {
            var payments = await db.FeePayments
                .AsNoTracking()
                .Include(p => p.FeeCharge)
                .Where(p => p.BankTransactionId == transactionId)
                .OrderBy(p => p.Id)
                .ToListAsync(ct);
            var memberId = payments
                .Select(p => p.FeeCharge?.MemberId)
                .FirstOrDefault(m => m.HasValue);
            if (memberId.HasValue)
            {
                var member = await db.Members
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.Id == memberId.Value, ct);
                memberName = member is null
                    ? null
                    : $"{member.FirstName} {member.LastName}".Trim();
            }

            var culture = CultureInfo.CurrentCulture;
            concepts = payments
                .Select(p => p.FeeCharge?.Concept ?? "")
                .Where(c => c.Length > 0)
                .Select(c => RecurringFeeCalendar.TryParseConcept(c, out var month)
                    ? RecurringFeeCalendar.FormatMonth(month, culture)
                    : c)
                .Distinct()
                .ToList();
        }

        return new DoneRow(transaction.Id, transaction.Status, memberName, concepts);
    }

    // Cada código de error tiene su texto en BankingText: nunca se enseña
    // ex.Message (castellano del servicio). El pago de más, además, ofrece
    // reintentar aceptándolo en la última cuota (BuildRetryAsync).
    private string FriendlyConfirmError(Exception ex) => ex switch
    {
        ReconciliationException rex => rex.Code switch
        {
            ReconciliationErrorCode.TransactionAlreadyReviewed => localizer["Reconcile_Error_AlreadyReviewed"],
            ReconciliationErrorCode.TransactionNotIncome => localizer["Reconcile_Error_NotIncome"],
            ReconciliationErrorCode.ChargeOfAnotherMember => localizer["Reconcile_Error_NotMemberCharge"],
            ReconciliationErrorCode.ChargeCancelled => localizer["Reconcile_Error_CancelledCharge"],
            ReconciliationErrorCode.ChargeAlreadyPaid => localizer["Reconcile_Error_PaidCharge"],
            ReconciliationErrorCode.ChargesExceedAmount => localizer["Reconcile_Error_TooManyCharges"],
            ReconciliationErrorCode.NoChargesGiven => localizer["Reconcile_Error_NoMonthlyFee"],
            _ => localizer["Reconcile_Error_NotFound"],
        },
        FeeOverpaymentException over => string.Format(
            localizer["Error_Overpayment_Remaining"],
            ChargePresentation.Money(over.Attempted - over.Pending)),
        KeyNotFoundException => localizer["Reconcile_Error_NotFound"],
        _ => localizer["Reconcile_Error_Unexpected"],
    };

    private async Task<IActionResult> ConfirmFailedAsync(
        int transactionId,
        int? accountId,
        int? page,
        int? memberId,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        Exception error,
        CancellationToken ct)
    {
        await LoadAsync(accountId, page, ct);
        var failed = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
        if (failed is null)
        {
            // El movimiento ya no está pendiente: doble envío tras confirmar
            // (o ya revisado por otro lado). Se enseña su estado en lugar
            // de un 400.
            var already = await LoadDoneAsync(transactionId, ct);
            if (already.Status == BankTransactionStatus.Unreviewed)
            {
                return BadRequest();
            }

            var done = already with
            {
                AccountId = accountId,
                MinScore = DefaultMinScore,
            };
            if (IsHtmx())
            {
                return Partial("_ReconcileDone", done);
            }

            return RedirectToPage("/Banking/Reconcile", new { accountId, page });
        }

        // Con recarga y sin ella se devuelve la fila con el error visible;
        // el pago de más, además, trae el formulario de reintento (con el
        // mismo mes y socio) para que funcione también sin JavaScript.
        OverpaymentRetry? retry = null;
        if (error is FeeOverpaymentException over && memberId.HasValue)
        {
            retry = await BuildRetryAsync(
                memberId.Value, chosenMonth, extraChargeIds, learnAlias,
                over.Attempted - over.Pending, failed, ct);
        }

        string message;
        int? errorMemberId = null;
        if (error is ReconciliationException rex && rex.Code == ReconciliationErrorCode.NoChargesGiven)
        {
            message = localizer["Reconcile_Error_NoMonthlyFee"];
            errorMemberId = memberId;
        }
        else
        {
            message = string.Format(
                localizer["Error_Confirm_Failed"], FriendlyConfirmError(error));
        }

        if (IsHtmx())
        {
            return Partial("_ReconcileRow", failed with { Error = message, ErrorMemberId = errorMemberId, Retry = retry });
        }

        Rows[Rows.IndexOf(failed)] = failed with { Error = message, ErrorMemberId = errorMemberId, Retry = retry };
        return Page();
    }

    // Datos del reintento con pago de más: mes elegido y cargos extra para
    // reenviarlos tal cual.
    private static Task<OverpaymentRetry?> BuildRetryAsync(
        int memberId,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        decimal remaining,
        PendingRow failed,
        CancellationToken ct)
    {
        _ = ct;
        var suggestion = failed.Suggestions.FirstOrDefault(s => s.Suggestion.MemberId == memberId);
        var name = suggestion?.MemberName;
        if (name is null)
        {
            var picker = failed.Picker?.Members.FirstOrDefault(m => m.MemberId == memberId);
            if (picker is null)
            {
                return Task.FromResult<OverpaymentRetry?>(null);
            }

            name = picker.MemberName;
        }

        var month = chosenMonth ?? suggestion?.SuggestedMonth?.ToString("yyyy-MM-dd");
        return Task.FromResult<OverpaymentRetry?>(new OverpaymentRetry(
            memberId, name, month, extraChargeIds, remaining, learnAlias));
    }

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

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

    public sealed record MonthChoice(
        DateOnly PeriodStart,
        int? ChargeId,
        decimal Amount,
        decimal Pending,
        bool Exists,
        bool Suggested,
        bool IsPaid = false);

    public sealed record DebtOption(int ChargeId, string Concept, decimal Pending);

    public sealed record SuggestionRow(
        PaymentSuggestion Suggestion,
        string MemberName,
        int MemberNumber,
        List<DebtOption> Charges,
        string? MemberAlias = null,
        string ConfidenceKey = "Reconcile_Confidence_Low",
        bool HasMonthlyFee = false,
        DateOnly? SuggestedMonth = null)
    {
        public List<MonthChoice> MonthChoices { get; init; } = [];

        public List<DateOnly> CoveredMonths { get; init; } = [];

        public List<DebtOption> ExtraCharges { get; init; } = [];
    }

    public sealed record PendingRow(
        BankTransaction Transaction,
        List<SuggestionRow> Suggestions,
        int? AccountId,
        int PageNumber,
        double MinScore,
        string? Error = null,
        int? ErrorMemberId = null,
        OverpaymentRetry? Retry = null,
        MemberPicker? Picker = null,
        bool Ambiguous = false);

    public sealed record OverpaymentRetry(
        int MemberId,
        string MemberName,
        string? ChosenMonth,
        int[] ExtraChargeIds,
        decimal Remaining,
        bool LearnAlias);

    public sealed record DoneRow(
        int TransactionId,
        BankTransactionStatus Status,
        string? MemberName,
        List<string> Concepts,
        int? AccountId = null,
        double MinScore = DefaultMinScore);

    public sealed record ManualMatch(
        PaymentCandidate Candidate,
        string Name,
        string? Alias);

    public sealed record ManualMember(
        int MemberId,
        string MemberName,
        int MemberNumber,
        bool HasMonthlyFee,
        DateOnly? SuggestedMonth,
        List<MonthChoice> MonthChoices,
        List<DebtOption> ExtraCharges,
        string? MemberAlias = null,
        int PageNumber = 1);

    public sealed record MemberPicker(
        int TransactionId,
        List<ManualMember> Members,
        int? AccountId,
        int PageNumber,
        double MinScore);

    public sealed record ReconcileList(
        List<BankAccount> Accounts,
        int? AccountId,
        List<PendingRow> Rows,
        double MinScore,
        int ConfirmableCount);
}
