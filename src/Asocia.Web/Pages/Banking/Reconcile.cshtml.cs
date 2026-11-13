using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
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

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public List<PendingRow> Rows { get; private set; } = [];

    // Se mantiene para los enlaces antiguos y los tests: siempre vale el
    // umbral fijo.
    public double MinScore => DefaultMinScore;

    public int ConfirmableCount { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? accountId, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        await LoadAsync(accountId, ct);
    }

    public async Task<IActionResult> OnPostConfirmAsync(
        int transactionId,
        int? accountId,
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
                transactionId, accountId, memberId, chosenMonth,
                extraChargeIds, learnAlias, NoMonthlyFeeError(memberId), ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is InvalidOperationException
            || ex is KeyNotFoundException
            || ex is ArgumentException)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, memberId, chosenMonth,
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
                transactionId, accountId, memberId, chosenMonth,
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

        return RedirectToPage(new { accountId });
    }

    public async Task<IActionResult> OnPostNotAFeeAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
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
            return await ConfirmFailedAsync(transactionId, accountId, null, null, [], false, ex, ct);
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
        return RedirectToPage(new { accountId });
    }

    public async Task<IActionResult> OnPostIgnoreAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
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
            return await ConfirmFailedAsync(transactionId, accountId, null, null, [], false, ex, ct);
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
        return RedirectToPage(new { accountId });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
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
            return await ConfirmFailedAsync(transactionId, accountId, null, null, [], false, ex, ct);
        }

        if (IsHtmx())
        {
            await LoadAsync(accountId, ct);
            var row = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (row is null)
            {
                return BadRequest();
            }

            return Partial("_ReconcileRow", row);
        }

        return RedirectToPage(new { accountId });
    }

    // Confirma de golpe los ingresos cuya mejor sugerencia llega al umbral
    // fijo y decide por sí sola. La masiva usa el mes de SuggestMonth para
    // los socios con cuota mensual. Siempre redirige.
    public async Task<IActionResult> OnPostConfirmAllAsync(
        int? accountId, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        await LoadAsync(accountId, ct);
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

        return RedirectToPage(new { accountId = AccountId });
    }

    // Buscador de socios para asignar a mano. Con htmx devuelve solo los
    // resultados; sin la cabecera HX-Request renderiza la página completa
    // con los resultados y el mes de esa fila (también sin JS).
    public async Task<IActionResult> OnGetSearchMembersAsync(
        int assign, string? q, int? accountId, string? minScore, CancellationToken ct)
    {
        _ = minScore;
        await LoadAsync(accountId, ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var candidates = await ReconciliationCandidates.LoadAsync(db, today, ct);
        var aliases = await LoadMemberAliasesAsync(ct);
        var matches = ManualSearch(candidates, q, aliases).Take(8).ToList();
        var manual = new List<ManualMember>();
        foreach (var match in matches)
        {
            manual.Add(await BuildManualAsync(match, today, ct));
        }

        var picker = new MemberPicker(assign, manual, AccountId, DefaultMinScore);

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

    private async Task LoadAsync(int? accountId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        await recurring.EnsureChargesAsync(today, ct);

        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(ct);
        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;

        if (AccountId is null)
        {
            return;
        }

        var candidates = await ReconciliationCandidates.LoadAsync(db, today, ct);
        var byMember = candidates.ToDictionary(c => c.MemberId);
        var aliases = await LoadMemberAliasesAsync(ct);
        var monthly = await LoadMonthlyMapAsync(ct);

        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == AccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        Rows = new List<PendingRow>();
        foreach (var transaction in transactions)
        {
            Rows.Add(await BuildRowAsync(transaction, byMember, aliases, monthly, ct));
        }

        ConfirmableCount = Rows.Count(r =>
            !r.Ambiguous
            && r.Suggestions.Count > 0
            && r.Suggestions[0].Suggestion.Score >= DefaultMinScore);
    }

    private async Task<PendingRow> BuildRowAsync(
        BankTransaction transaction,
        Dictionary<int, PaymentCandidate> byMember,
        IReadOnlyDictionary<int, string?> aliases,
        Dictionary<int, MonthlyInfo> monthly,
        CancellationToken ct)
    {
        var suggestions = matcher.Suggest(transaction, byMember.Values.ToList());
        var top = suggestions.Take(2).ToList();
        var ambiguous = top.Count == 0
            || !BulkConfirmationRules.IsDecisive(
                top[0],
                top.Count > 1 ? top[1] : null,
                weights);
        var rows = new List<SuggestionRow>();
        foreach (var s in suggestions)
        {
            rows.Add(await BuildSuggestionAsync(s, transaction, byMember[s.MemberId], monthly, aliases, ct));
        }

        return new PendingRow(transaction, rows, AccountId, DefaultMinScore, Ambiguous: ambiguous);
    }

    private async Task<SuggestionRow> BuildSuggestionAsync(
        PaymentSuggestion suggestion,
        BankTransaction transaction,
        PaymentCandidate candidate,
        Dictionary<int, MonthlyInfo> monthly,
        IReadOnlyDictionary<int, string?> aliases,
        CancellationToken ct)
    {
        aliases.TryGetValue(suggestion.MemberId, out var alias);
        var memberName = $"{candidate.FirstName} {candidate.LastName}".Trim();
        var confidence = ConfidenceKey(suggestion.Score);

        if (!monthly.TryGetValue(suggestion.MemberId, out var info) || !info.IsValid)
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

        // Con cuota mensual, la sugerencia propone el mes de SuggestMonth
        // (con su reparto si el importe da para varios) en lugar de las
        // cuotas del emparejador. Se releen los pendientes para incluir el
        // cargo que SuggestMonth haya podido crear.
        var suggested = await recurring.SuggestMonthAsync(suggestion.MemberId, transaction.BookingDate, ct);
        var allocation = await recurring.OrderChargesForAmountAsync(
            suggestion.MemberId, suggested.PeriodStart, transaction.Amount, ct);
        var options = await recurring.GetMonthOptionsAsync(
            suggestion.MemberId, DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime), ct);

        var pending = await LoadPendingAsync(suggestion.MemberId, ct);
        var byChargeId = pending.ToDictionary(c => c.ChargeId);
        var display = allocation
            .Select(id => byChargeId.TryGetValue(id, out var c) ? c : null)
            .Where(c => c is not null)
            .Select(c => new DebtOption(c!.ChargeId, c.Concept, c.Pending))
            .ToList();
        var covered = display
            .Select(c => byChargeId[c.ChargeId].PeriodStart)
            .Where(m => m.HasValue)
            .Select(m => m!.Value)
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        var recurringTypeId = info.FeeTypeId;
        var extras = pending
            .Where(c => c.FeeTypeId != recurringTypeId
                && !allocation.Contains(c.ChargeId)
                && c.Pending > 0)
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
            SuggestedMonth: suggested.PeriodStart)
        {
            MonthChoices = options
                .Select(o => new MonthChoice(
                    o.PeriodStart, o.ChargeId, o.Amount, o.Pending, o.Exists,
                    Suggested: o.PeriodStart == suggested.PeriodStart))
                .ToList(),
            CoveredMonths = covered,
            ExtraCharges = extras,
        };
    }

    private async Task<List<PendingChargeView>> LoadPendingAsync(int memberId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Payments)
            .Where(c => c.MemberId == memberId && c.CancelledAtUtc == null)
            .ToListAsync(ct);
        return charges
            .Select(c =>
            {
                var state = FeeChargeStatusCalculator.Compute(c, c.Payments, today);
                return new PendingChargeView(
                    c.Id, c.FeeTypeId, c.Concept, c.PeriodStart, state.PendingAmount);
            })
            .Where(c => c.Pending > 0)
            .ToList();
    }

    private sealed record PendingChargeView(
        int ChargeId, int FeeTypeId, string Concept, DateOnly? PeriodStart, decimal Pending);

    private async Task<ManualMember> BuildManualAsync(
        ManualMatch match, DateOnly today, CancellationToken ct)
    {
        var monthly = await LoadMonthlyMapAsync(ct);
        if (!monthly.TryGetValue(match.Candidate.MemberId, out var info) || !info.IsValid)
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
                MemberAlias: match.Alias);
        }

        var options = await recurring.GetMonthOptionsAsync(match.Candidate.MemberId, today, ct);
        var suggested = await recurring.SuggestMonthAsync(
            match.Candidate.MemberId, today, ct);
        var pending = await LoadPendingAsync(match.Candidate.MemberId, ct);
        var extras = pending
            .Where(c => c.FeeTypeId != info.FeeTypeId)
            .Select(c => new DebtOption(c.ChargeId, c.Concept, c.Pending))
            .ToList();
        return new ManualMember(
            match.Candidate.MemberId,
            match.Name,
            match.Candidate.MemberNumber,
            HasMonthlyFee: true,
            SuggestedMonth: suggested.PeriodStart,
            MonthChoices: options
                .Select(o => new MonthChoice(
                    o.PeriodStart, o.ChargeId, o.Amount, o.Pending, o.Exists,
                    Suggested: o.PeriodStart == suggested.PeriodStart))
                .ToList(),
            ExtraCharges: extras,
            MemberAlias: match.Alias);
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
            .Where(m => m.LeftOn == null)
            .ToDictionaryAsync(m => m.Id, m => m.Alias, ct);

    private async Task<Dictionary<int, MonthlyInfo>> LoadMonthlyMapAsync(CancellationToken ct) =>
        (await db.Members
            .AsNoTracking()
            .Where(m => m.RecurringFeeTypeId != null)
            .Include(m => m.RecurringFeeType)
            .Select(m => new
            {
                m.Id,
                FeeTypeId = m.RecurringFeeTypeId!.Value,
                IsValid = m.RecurringFeeType != null
                    && m.RecurringFeeType.IsActive
                    && m.RecurringFeeType.Period == FeePeriod.Monthly,
            })
            .ToListAsync(ct))
            .ToDictionary(m => m.Id, m => new MonthlyInfo(m.FeeTypeId, m.IsValid));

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
        if (chosenMonth is not null && DateOnly.TryParse(chosenMonth, out var parsed))
        {
            month = new DateOnly(parsed.Year, parsed.Month, 1);
        }
        else
        {
            month = (await recurring.SuggestMonthAsync(memberId, transaction.BookingDate, ct)).PeriodStart;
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
        int? memberId,
        string? chosenMonth,
        int[] extraChargeIds,
        bool learnAlias,
        Exception error,
        CancellationToken ct)
    {
        await LoadAsync(accountId, ct);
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

            return RedirectToPage(new { accountId });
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
        bool Suggested);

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
        string? MemberAlias = null);

    public sealed record MemberPicker(
        int TransactionId,
        List<ManualMember> Members,
        int? AccountId,
        double MinScore);

    public sealed record ReconcileList(
        List<BankAccount> Accounts,
        int? AccountId,
        List<PendingRow> Rows,
        double MinScore,
        int ConfirmableCount);

    private sealed record MonthlyInfo(int FeeTypeId, bool IsValid);
}
