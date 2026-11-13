using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger;

// Clasificar gastos pendientes y ingresos marcados como «No es cuota».
// Cada tarjeta se clasifica con htmx sin recargar (el parcial sustituye la
// tarjeta); sin JavaScript el formulario hace POST normal y redirige (PRG).
[Authorize(Policy = Policies.Treasury)]
public sealed class ClassifyModel(
    AsociaDbContext db,
    ICategorizationService categorization,
    ICurrentMember current,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public const int PageSize = 25;

    public IStringLocalizer<LedgerText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public string KindFilter { get; private set; } = "all";

    public List<Card> Rows { get; private set; } = [];

    public int TotalPending { get; private set; }

    // Pendientes con sugerencia en toda la instalacion: es lo que clasifica
    // «Aplicar todas las sugerencias».
    public int SuggestedCount { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        await LoadAsync(accountId, kind, pageNumber, ct);
    }

    public async Task<IActionResult> OnPostClassifyAsync(
        int transactionId,
        int categoryId,
        RuleScope learn,
        int? accountId,
        string? kind,
        int? pageNumber,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await categorization.ClassifyAsync(transactionId, categoryId, learn, reviewer.Value, ct);
        }
        catch (CategorizationException ex)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, FriendlyError(ex), ct);
        }
        catch (Exception ex) when (ex is DbUpdateException || ex is InvalidOperationException)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, L["Classify_Error_Unexpected"], ct);
        }

        var categoryName = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(ct) ?? "";

        if (IsHtmx())
        {
            return Partial("_ClassifyDone", new Done(
                transactionId, categoryName, accountId, NormalizeKind(kind), pageNumber ?? 1));
        }

        StatusMessage = string.Format(L["Classify_Done"], categoryName);
        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        try
        {
            await categorization.UnclassifyAsync(transactionId, ct);
        }
        catch (CategorizationException ex)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, FriendlyError(ex), ct);
        }

        if (IsHtmx())
        {
            await LoadAsync(accountId, kind, pageNumber, ct);
            var card = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (card is null)
            {
                return BadRequest();
            }

            return Partial("_ClassifyCard", card);
        }

        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public async Task<IActionResult> OnPostApplyAllAsync(
        int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        var count = await categorization.ApplySuggestionsAsync(reviewer.Value, ct);
        StatusMessage = string.Format(L["Classify_ApplyAll_Done"], count);
        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public string FriendlyError(CategorizationException ex) => ex.Code switch
    {
        CategorizationErrorCode.TransactionNotClassifiable => L["Classify_Error_NotClassifiable"],
        CategorizationErrorCode.CategoryKindMismatch => L["Classify_Error_KindMismatch"],
        CategorizationErrorCode.CategoryInactive => L["Classify_Error_Inactive"],
        _ => L["Classify_Error_NotFound"],
    };

    private async Task LoadAsync(int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        KindFilter = NormalizeKind(kind);
        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(ct);
        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;

        if (AccountId is null)
        {
            return;
        }

        var rules = await db.CategoryRules
            .Include(r => r.Category)
            .AsNoTracking()
            .ToListAsync(ct);
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        // Lo que se puede clasificar: gastos sin revisar e ingresos que el
        // tesorero ya marco como «No es cuota».
        var pending = PendingQuery()
            .Where(t => t.BankAccountId == AccountId);
        if (KindFilter == "expense")
        {
            pending = pending.Where(t => t.Amount < 0);
        }
        else if (KindFilter == "income")
        {
            pending = pending.Where(t => t.Amount > 0);
        }

        TotalPending = await pending.CountAsync(ct);
        PageCount = Math.Max(1, (TotalPending + PageSize - 1) / PageSize);
        PageNumber = Math.Min(Math.Max(1, pageNumber ?? 1), PageCount);

        var transactions = await pending
            .AsNoTracking()
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        Rows = transactions
            .Select(t => BuildCard(t, rules, categories))
            .ToList();

        var allPending = await PendingQuery().AsNoTracking().ToListAsync(ct);
        SuggestedCount = allPending.Count(t => categorization.Suggest(t, rules) is not null);
    }

    private IQueryable<BankTransaction> PendingQuery() =>
        db.BankTransactions.Where(t =>
            (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
            || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee));

    private Card BuildCard(
        BankTransaction transaction,
        IReadOnlyList<CategoryRule> rules,
        IReadOnlyList<LedgerCategory> categories,
        string? error = null)
    {
        var kind = transaction.Amount < 0 ? LedgerCategoryKind.Expense : LedgerCategoryKind.Income;
        var options = categories
            .Where(c => c.Kind == kind || c.Kind == LedgerCategoryKind.Transfer)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToList();
        return new Card(
            transaction,
            categorization.Suggest(transaction, rules),
            options,
            string.IsNullOrWhiteSpace(transaction.Details),
            AccountId,
            KindFilter,
            PageNumber,
            error);
    }

    private async Task<IActionResult> FailedAsync(
        int transactionId,
        int? accountId,
        string? kind,
        int? pageNumber,
        string message,
        CancellationToken ct)
    {
        await LoadAsync(accountId, kind, pageNumber, ct);
        var card = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
        if (card is null)
        {
            // El movimiento ya no esta pendiente (doble envio): se avisa sin
            // romper la pagina.
            ErrorMessage = message;
            return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
        }

        var failed = card with { Error = message };
        if (IsHtmx())
        {
            return Partial("_ClassifyCard", failed);
        }

        Rows[Rows.IndexOf(card)] = failed;
        return Page();
    }

    private static string NormalizeKind(string? kind) =>
        kind is "expense" or "income" ? kind : "all";

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

    public sealed record Card(
        BankTransaction Transaction,
        LedgerCategory? Suggested,
        List<LedgerCategory> Categories,
        bool DetailsEmpty,
        int? AccountId,
        string Kind,
        int PageNumber,
        string? Error = null);

    public sealed record Done(
        int TransactionId,
        string CategoryName,
        int? AccountId,
        string Kind,
        int PageNumber);
}
