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

// Movimientos ya clasificados del ano elegido, con sus totales por categoria.
[Authorize(Policy = Policies.Treasury)]
public sealed class MovementsModel(
    AsociaDbContext db,
    ICategorizationService categorization,
    ICurrentMember current,
    TimeProvider timeProvider,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public List<int> Years { get; private set; } = [];

    public int Year { get; private set; }

    public int? CategoryId { get; private set; }

    public List<LedgerCategory> Categories { get; private set; } = [];

    public List<MovementRow> Rows { get; private set; } = [];

    public List<CategoryTotal> Totals { get; private set; } = [];

    public decimal TotalExpenses { get; private set; }

    public decimal TotalIncomes { get; private set; }

    public decimal TotalBalance => TotalIncomes - TotalExpenses;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? year, int? categoryId, CancellationToken ct)
    {
        Categories = await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        var dates = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null)
            .Select(t => t.BookingDate)
            .ToListAsync(ct);
        var currentYear = timeProvider.GetUtcNow().Year;
        Years = dates
            .Select(d => d.Year)
            .Append(currentYear)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();
        Year = year is >= 1 and <= 9999 ? year.Value : currentYear;
        CategoryId = categoryId;

        var start = new DateOnly(Year, 1, 1);
        var end = new DateOnly(Year, 12, 31);

        var query = db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null && t.BookingDate >= start && t.BookingDate <= end);
        if (CategoryId is not null)
        {
            query = query.Where(t => t.CategoryId == CategoryId);
        }

        var transactions = await query
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        var byId = Categories.ToDictionary(c => c.Id);
        Rows = transactions
            .Select(t => BuildRow(t, byId))
            .ToList();

        await LoadTotalsAsync(start, end, ct);
    }

    public async Task<IActionResult> OnPostChangeCategoryAsync(
        int transactionId,
        int newCategoryId,
        int? year,
        int? categoryId,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await categorization.ClassifyAsync(
                transactionId, newCategoryId, RuleScope.None, reviewer.Value, ct);
            StatusMessage = L["Movements_Changed"];
        }
        catch (CategorizationException ex)
        {
            ErrorMessage = FriendlyError(ex);
        }

        return RedirectToPage("/Ledger/Movements", new { year, categoryId });
    }

    public async Task<IActionResult> OnPostRemoveCategoryAsync(
        int transactionId, int? year, int? categoryId, CancellationToken ct)
    {
        try
        {
            await categorization.UnclassifyAsync(transactionId, ct);
            StatusMessage = L["Movements_Removed"];
        }
        catch (CategorizationException ex)
        {
            ErrorMessage = FriendlyError(ex);
        }

        return RedirectToPage("/Ledger/Movements", new { year, categoryId });
    }

    private string FriendlyError(CategorizationException ex) => ex.Code switch
    {
        CategorizationErrorCode.TransactionNotClassifiable => L["Classify_Error_NotClassifiable"],
        CategorizationErrorCode.CategoryKindMismatch => L["Classify_Error_KindMismatch"],
        CategorizationErrorCode.CategoryInactive => L["Classify_Error_Inactive"],
        _ => L["Classify_Error_NotFound"],
    };

    private MovementRow BuildRow(BankTransaction transaction, Dictionary<int, LedgerCategory> byId)
    {
        LedgerCategory? category = null;
        if (transaction.CategoryId is { } id)
        {
            byId.TryGetValue(id, out category);
        }

        var kind = transaction.Amount < 0 ? LedgerCategoryKind.Expense : LedgerCategoryKind.Income;
        var options = Categories
            .Where(c => (c.Kind == kind || c.Kind == LedgerCategoryKind.Transfer)
                && (c.IsActive || c.Id == transaction.CategoryId))
            .ToList();
        return new MovementRow(transaction, category, options);
    }

    private async Task LoadTotalsAsync(DateOnly start, DateOnly end, CancellationToken ct)
    {
        // Los totales son del ano completo: el filtro por categoria solo
        // afecta a la tabla de movimientos, no al resumen.
        var data = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null && t.BookingDate >= start && t.BookingDate <= end)
            .Select(t => new { CategoryId = t.CategoryId!.Value, t.Amount })
            .ToListAsync(ct);

        var byId = Categories.ToDictionary(c => c.Id);
        Totals = data
            .GroupBy(t => t.CategoryId)
            .Select(g =>
            {
                var expenses = g.Where(t => t.Amount < 0).Sum(t => -t.Amount);
                var incomes = g.Where(t => t.Amount > 0).Sum(t => t.Amount);
                var name = byId.TryGetValue(g.Key, out var category) ? category.Name : "";
                return new CategoryTotal(name, expenses, incomes);
            })
            .OrderBy(t => t.CategoryName)
            .ToList();

        TotalExpenses = Totals.Sum(t => t.Expenses);
        TotalIncomes = Totals.Sum(t => t.Incomes);
    }

    public sealed record MovementRow(
        BankTransaction Transaction,
        LedgerCategory? Category,
        List<LedgerCategory> Options);

    public sealed record CategoryTotal(string CategoryName, decimal Expenses, decimal Incomes)
    {
        public decimal Balance => Incomes - Expenses;
    }
}
