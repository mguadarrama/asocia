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

// Revisión de ingresos sin revisar: la app propone socio y deudas, el
// tesorero confirma, corrige, asigna a mano o marca qué es. Cada fila se
// confirma con htmx sin recargar (el parcial sustituye la fila); sin
// JavaScript el formulario hace POST normal y redirige (PRG).
[Authorize(Policy = Policies.Treasury)]
public sealed class ReconcileModel(
    AsociaDbContext db,
    IPaymentMatcher matcher,
    MatchingWeights weights,
    IPaymentReconciliationService reconciliation,
    ICurrentMember current,
    TimeProvider timeProvider,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public const double DefaultMinScore = 0.9;

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public List<PendingRow> Rows { get; private set; } = [];

    public double MinScore { get; private set; } = DefaultMinScore;

    public int ConfirmableCount { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? accountId, string? minScore, CancellationToken ct)
    {
        MinScore = ParseMinScore(minScore);
        await LoadAsync(accountId, ct);
    }

    public async Task<IActionResult> OnPostConfirmAsync(
        int transactionId,
        int? accountId,
        int memberId,
        int[] chargeIds,
        bool learnAlias,
        bool allowOverpayment,
        string? minScore,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await reconciliation.ConfirmAsync(
                transactionId, memberId, chargeIds, learnAlias, reviewer.Value, allowOverpayment, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is FeeOverpaymentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return await ConfirmFailedAsync(
                transactionId, accountId, memberId, chargeIds, learnAlias, minScore, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = ParseMinScore(minScore),
            });
        }

        return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
    }

    public async Task<IActionResult> OnPostNotAFeeAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
    {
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
            return await ConfirmFailedAsync(transactionId, accountId, null, [], false, minScore, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = ParseMinScore(minScore),
            });
        }

        StatusMessage = localizer["Reconcile_NotAFeeSummary"];
        return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
    }

    public async Task<IActionResult> OnPostIgnoreAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
    {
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
            return await ConfirmFailedAsync(transactionId, accountId, null, [], false, minScore, ex, ct);
        }

        if (IsHtmx())
        {
            var done = await LoadDoneAsync(transactionId, ct);
            return Partial("_ReconcileDone", done with
            {
                AccountId = accountId,
                MinScore = ParseMinScore(minScore),
            });
        }

        StatusMessage = localizer["Reconcile_IgnoredSummary"];
        return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, string? minScore, CancellationToken ct)
    {
        try
        {
            await reconciliation.UndoAsync(transactionId, ct);
        }
        catch (Exception ex) when (ex is ReconciliationException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, null, [], false, minScore, ex, ct);
        }

        if (IsHtmx())
        {
            MinScore = ParseMinScore(minScore);
            await LoadAsync(accountId, ct);
            var row = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (row is null)
            {
                return BadRequest();
            }

            return Partial("_ReconcileRow", row);
        }

        return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
    }

    // Confirma de golpe los ingresos cuya mejor sugerencia llega a la
    // puntuación mínima y decide por sí sola. Siempre redirige.
    public async Task<IActionResult> OnPostConfirmAllAsync(
        int? accountId, string? minScore, CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        // El umbral viene del formulario: se valida (0,5-1,0) y se pasa al
        // servicio. Sin esto se ignoraba y se usaba siempre el 0,9.
        MinScore = Math.Clamp(ParseMinScore(minScore), 0.5, 1.0);
        await LoadAsync(accountId, ct);
        if (AccountId is null)
        {
            return Page();
        }

        try
        {
            var result = await reconciliation.ConfirmAllAsync(
                AccountId.Value, MinScore, reviewer.Value, ct);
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

        return RedirectToPage(new { accountId = AccountId, minScore = FormatMinScore(MinScore) });
    }

    // Buscador de socios para asignar a mano. Con htmx devuelve solo los
    // resultados; sin la cabecera HX-Request renderiza la página completa
    // con los resultados y las casillas de esa fila (también sin JS).
    public async Task<IActionResult> OnGetSearchMembersAsync(
        int assign, string? q, int? accountId, string? minScore, CancellationToken ct)
    {
        MinScore = ParseMinScore(minScore);
        await LoadAsync(accountId, ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var candidates = await ReconciliationCandidates.LoadAsync(db, today, ct);
        var aliases = await LoadMemberAliasesAsync(ct);
        var matches = ManualSearch(candidates, q, aliases).Take(8).ToList();
        var picker = new MemberPicker(assign, matches, AccountId, MinScore);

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
        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(ct);
        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;

        if (AccountId is null)
        {
            return;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var candidates = await ReconciliationCandidates.LoadAsync(db, today, ct);
        var byMember = candidates.ToDictionary(c => c.MemberId);
        var aliases = await LoadMemberAliasesAsync(ct);

        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == AccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        Rows = transactions.Select(t => BuildRow(t, byMember, aliases)).ToList();
        ConfirmableCount = Rows.Count(r =>
            !r.Ambiguous
            && r.Suggestions.Count > 0
            && r.Suggestions[0].Suggestion.Score >= MinScore);
    }

    private PendingRow BuildRow(
        BankTransaction transaction,
        Dictionary<int, PaymentCandidate> byMember,
        IReadOnlyDictionary<int, string?> aliases)
    {
        var suggestions = matcher.Suggest(transaction, byMember.Values.ToList());
        var top = suggestions.Take(2).ToList();
        var ambiguous = top.Count == 0
            || !BulkConfirmationRules.IsDecisive(
                top[0],
                top.Count > 1 ? top[1] : null,
                weights);
        var rows = suggestions.Select(s =>
        {
            var candidate = byMember[s.MemberId];
            var charges = s.FeeChargeIds
                .Select(id => candidate.PendingCharges.First(c => c.ChargeId == id))
                .Select(c => new DebtOption(c.ChargeId, c.Concept, c.PendingAmount))
                .ToList();
            aliases.TryGetValue(s.MemberId, out var alias);
            return new SuggestionRow(
                s,
                $"{candidate.FirstName} {candidate.LastName}".Trim(),
                candidate.MemberNumber,
                charges,
                string.IsNullOrWhiteSpace(alias) ? null : alias,
                ConfidenceKey(s.Score));
        }).ToList();

        return new PendingRow(transaction, rows, AccountId, MinScore, Ambiguous: ambiguous);
    }

    // Etiqueta de seguridad de la sugerencia, con umbrales de la
    // configuración que ya existe (sin números fijos en las vistas): a
    // partir de la puntuación mínima de la página es «Muy probable» (es
    // lo que confirmaría de golpe), por encima del umbral de nombre de
    // MatchingWeights es «Probable» y si no «Dudosa».
    private string ConfidenceKey(double score) =>
        score >= MinScore ? "Reconcile_Confidence_High"
        : score >= weights.NameThreshold ? "Reconcile_Confidence_Medium"
        : "Reconcile_Confidence_Low";

    // El alias del socio es solo informativo: se carga aparte para no tocar
    // el emparejador ni su puntuación.
    private async Task<Dictionary<int, string?>> LoadMemberAliasesAsync(CancellationToken ct) =>
        await db.Members
            .AsNoTracking()
            .Where(m => m.LeftOn == null)
            .ToDictionaryAsync(m => m.Id, m => m.Alias, ct);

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

            concepts = payments
                .Select(p => p.FeeCharge?.Concept ?? "")
                .Where(c => c.Length > 0)
                .Distinct()
                .ToList();
        }

        return new DoneRow(transaction.Id, transaction.Status, memberName, concepts);
    }

    // Cada código de error tiene su texto en BankingText: nunca se enseña
    // ex.Message (castellano del servicio). El pago de más, además, ofrece
    // reintentar aceptándolo en la última deuda (BuildRetryAsync).
    private string FriendlyConfirmError(Exception ex) => ex switch
    {
        ReconciliationException rex => rex.Code switch
        {
            ReconciliationErrorCode.TransactionAlreadyReviewed => localizer["Reconcile_Error_AlreadyReviewed"],
            ReconciliationErrorCode.TransactionNotIncome => localizer["Reconcile_Error_NotIncome"],
            ReconciliationErrorCode.ChargeOfAnotherMember => localizer["Reconcile_Error_NotMemberDebt"],
            ReconciliationErrorCode.ChargeCancelled => localizer["Reconcile_Error_CancelledDebt"],
            ReconciliationErrorCode.ChargeAlreadyPaid => localizer["Reconcile_Error_PaidDebt"],
            ReconciliationErrorCode.ChargesExceedAmount => localizer["Reconcile_Error_TooManyDebts"],
            ReconciliationErrorCode.NoChargesGiven => localizer["Reconcile_Error_NoDebts"],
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
        int[] chargeIds,
        bool learnAlias,
        string? minScore,
        Exception error,
        CancellationToken ct)
    {
        MinScore = ParseMinScore(minScore);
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
                MinScore = MinScore,
            };
            if (IsHtmx())
            {
                return Partial("_ReconcileDone", done);
            }

            return RedirectToPage(new { accountId, minScore = FormatMinScore(MinScore) });
        }

        // Con recarga y sin ella se devuelve la fila con el error visible;
        // el pago de más, además, trae el formulario de reintento (con los
        // mismos socio y deudas) para que funcione también sin JavaScript.
        OverpaymentRetry? retry = null;
        if (error is FeeOverpaymentException over && memberId.HasValue)
        {
            retry = await BuildRetryAsync(
                memberId.Value, chargeIds, learnAlias, over.Attempted - over.Pending, ct);
        }

        var message = string.Format(
            localizer["Error_Confirm_Failed"], FriendlyConfirmError(error));
        if (IsHtmx())
        {
            return Partial("_ReconcileRow", failed with { Error = message, Retry = retry });
        }

        Rows[Rows.IndexOf(failed)] = failed with { Error = message, Retry = retry };
        return Page();
    }

    // Datos del reintento con pago de más: socio y deudas elegidos (con sus
    // conceptos y pendientes actuales) para reenviarlos tal cual.
    private async Task<OverpaymentRetry?> BuildRetryAsync(
        int memberId,
        int[] chargeIds,
        bool learnAlias,
        decimal remaining,
        CancellationToken ct)
    {
        var member = await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (member is null || chargeIds.Length == 0)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Payments)
            .Where(c => chargeIds.Contains(c.Id))
            .ToListAsync(ct);
        var options = chargeIds
            .Select(id => charges.FirstOrDefault(c => c.Id == id))
            .Where(c => c is not null)
            .Select(c =>
            {
                var state = FeeChargeStatusCalculator.Compute(c!, c!.Payments, today);
                return new DebtOption(c!.Id, c.Concept, state.PendingAmount);
            })
            .ToList();
        if (options.Count == 0)
        {
            return null;
        }

        return new OverpaymentRetry(
            memberId,
            $"{member.FirstName} {member.LastName}".Trim(),
            options,
            remaining,
            learnAlias);
    }

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

    private static double ParseMinScore(string? text)
    {
        if (MoneyText.TryParse(text, out var parsed))
        {
            var value = (double)parsed;
            if (value is >= 0 and <= 1)
            {
                return value;
            }
        }

        return DefaultMinScore;
    }

    private static string FormatMinScore(double value) =>
        value.ToString("0.0", CultureInfo.InvariantCulture);

    private static List<ManualMember> ManualSearch(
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
                return new ManualMember(
                    c.MemberId,
                    $"{c.FirstName} {c.LastName}".Trim(),
                    c.MemberNumber,
                    c.PendingCharges
                        .Select(p => new DebtOption(p.ChargeId, p.Concept, p.PendingAmount))
                        .ToList(),
                    cleanAlias);
            })
            .ToList();
    }

    public sealed record DebtOption(int ChargeId, string Concept, decimal Pending);

    public sealed record SuggestionRow(
        PaymentSuggestion Suggestion,
        string MemberName,
        int MemberNumber,
        List<DebtOption> Charges,
        string? MemberAlias = null,
        string ConfidenceKey = "Reconcile_Confidence_Low");

    public sealed record PendingRow(
        BankTransaction Transaction,
        List<SuggestionRow> Suggestions,
        int? AccountId,
        double MinScore,
        string? Error = null,
        OverpaymentRetry? Retry = null,
        MemberPicker? Picker = null,
        bool Ambiguous = false);

    public sealed record OverpaymentRetry(
        int MemberId,
        string MemberName,
        List<DebtOption> Charges,
        decimal Remaining,
        bool LearnAlias);
    public sealed record DoneRow(
        int TransactionId,
        BankTransactionStatus Status,
        string? MemberName,
        List<string> Concepts,
        int? AccountId = null,
        double MinScore = DefaultMinScore);

    public sealed record ManualMember(
        int MemberId,
        string MemberName,
        int MemberNumber,
        List<DebtOption> Debts,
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
}
