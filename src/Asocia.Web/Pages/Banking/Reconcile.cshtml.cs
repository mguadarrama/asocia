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
                transactionId, memberId, chargeIds, learnAlias, reviewer.Value, ct);
        }
        catch (Exception ex) when (ex is KeyNotFoundException
            || ex is FeeOverpaymentException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, minScore, FriendlyConfirmError(ex), ct);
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
        catch (Exception ex) when (ex is KeyNotFoundException || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, minScore, ex.Message, ct);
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
        catch (Exception ex) when (ex is KeyNotFoundException || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, minScore, ex.Message, ct);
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
        catch (Exception ex) when (ex is KeyNotFoundException || ex is InvalidOperationException)
        {
            return await ConfirmFailedAsync(transactionId, accountId, minScore, ex.Message, ct);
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
    // puntuación mínima. Siempre redirige (la lista entera cambia).
    public async Task<IActionResult> OnPostConfirmAllAsync(
        int? accountId, string? minScore, CancellationToken ct)
    {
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
            var confirmed = await reconciliation.ConfirmAllAsync(
                AccountId.Value, MinScore, reviewer.Value, ct);
            StatusMessage = string.Format(
                localizer["Reconcile_ConfirmAll_Done"], confirmed);
        }
        catch (Exception ex) when (ex is KeyNotFoundException
            || ex is FeeOverpaymentException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            ErrorMessage = string.Format(
                localizer["Error_Confirm_Failed"], FriendlyConfirmError(ex));
        }

        return RedirectToPage(new { accountId = AccountId, minScore = FormatMinScore(MinScore) });
    }

    // Buscador de socios para asignar a mano. Con htmx devuelve solo los
    // resultados; sin JavaScript redirige a la página (la búsqueda manual
    // necesita JS, pero confirmar sugerencias funciona sin él).
    public async Task<IActionResult> OnPostSearchMembersAsync(
        int transactionId, int? accountId, string? query, string? minScore, CancellationToken ct)
    {
        if (!IsHtmx())
        {
            return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
        }

        var transaction = await db.BankTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct);
        if (transaction is null)
        {
            return NotFound();
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var candidates = await ReconciliationCandidates.LoadAsync(db, today, ct);
        var matches = ManualSearch(candidates, query).Take(8).ToList();

        return Partial("_MemberPicker", new MemberPicker(transactionId, matches, accountId, ParseMinScore(minScore)));
    }

    public string FormatScore(double score) =>
        string.Format(localizer["Reconcile_Score"], score);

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

        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == AccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        Rows = transactions.Select(t => BuildRow(t, byMember)).ToList();
        ConfirmableCount = Rows.Count(r =>
            r.Suggestions.Count > 0 && r.Suggestions[0].Suggestion.Score >= MinScore);
    }

    private PendingRow BuildRow(BankTransaction transaction, Dictionary<int, PaymentCandidate> byMember)
    {
        var suggestions = matcher.Suggest(transaction, byMember.Values.ToList());
        var rows = suggestions.Select(s =>
        {
            var candidate = byMember[s.MemberId];
            var charges = s.FeeChargeIds
                .Select(id => candidate.PendingCharges.First(c => c.ChargeId == id))
                .Select(c => new DebtOption(c.ChargeId, c.Concept, c.PendingAmount))
                .ToList();
            return new SuggestionRow(
                s,
                $"{candidate.FirstName} {candidate.LastName}".Trim(),
                candidate.MemberNumber,
                charges);
        }).ToList();

        return new PendingRow(transaction, rows, AccountId, MinScore);
    }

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

    private string FriendlyConfirmError(Exception ex) => ex switch
    {
        FeeOverpaymentException over =>
        string.Format(
            localizer["Error_Overpayment_Remaining"],
            ChargePresentation.Money(over.Attempted - over.Pending)),
        _ => ex.Message,
    };

    private async Task<IActionResult> ConfirmFailedAsync(
        int transactionId,
        int? accountId,
        string? minScore,
        string error,
        CancellationToken ct)
    {
        if (IsHtmx())
        {
            // Sin recarga no hay a dónde redirigir: se devuelve la fila con
            // el error visible.
            MinScore = ParseMinScore(minScore);
            await LoadAsync(accountId, ct);
            var failed = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (failed is null)
            {
                return BadRequest();
            }

            return Partial("_ReconcileRow", failed with { Error = error });
        }

        ErrorMessage = string.Format(localizer["Error_Confirm_Failed"], error);
        return RedirectToPage(new { accountId, minScore = FormatMinScore(ParseMinScore(minScore)) });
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

    private static List<ManualMember> ManualSearch(List<PaymentCandidate> candidates, string? query)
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

                var name = PayerTextNormalizer.Tokenize(c.FirstName + " " + c.LastName);
                return tokens.Count > 0 && tokens.All(t =>
                    name.Any(n => string.Equals(n, t, StringComparison.Ordinal)
                        || (n.Length >= 5 && t.Length >= 5
                            && PayerTextNormalizer.EditDistanceCapped(n, t, 1) <= 1)));
            })
            .Select(c => new ManualMember(
                c.MemberId,
                $"{c.FirstName} {c.LastName}".Trim(),
                c.MemberNumber,
                c.PendingCharges
                    .Select(p => new DebtOption(p.ChargeId, p.Concept, p.PendingAmount))
                    .ToList()))
            .ToList();
    }

    public sealed record DebtOption(int ChargeId, string Concept, decimal Pending);

    public sealed record SuggestionRow(
        PaymentSuggestion Suggestion,
        string MemberName,
        int MemberNumber,
        List<DebtOption> Charges);

    public sealed record PendingRow(
        BankTransaction Transaction,
        List<SuggestionRow> Suggestions,
        int? AccountId,
        double MinScore,
        string? Error = null);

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
        List<DebtOption> Debts);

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
