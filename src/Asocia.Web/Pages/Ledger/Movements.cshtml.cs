using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger;

// Movimientos ya clasificados del ano elegido, con sus totales por categoria.
// Las lecturas las hace ILedgerMovementQueryService y los cambios de
// categoria, ICategorizationService.
[Authorize(Policy = Policies.Treasury)]
public sealed class MovementsModel(
    ILedgerMovementQueryService movements,
    ICategorizationService categorization,
    ICurrentMember current,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public IReadOnlyList<int> Years { get; private set; } = [];

    public int Year { get; private set; }

    public int? CategoryId { get; private set; }

    public IReadOnlyList<LedgerCategoryItem> Categories { get; private set; } = [];

    public IReadOnlyList<ClassifiedMovementRow> Rows { get; private set; } = [];

    public IReadOnlyList<MovementCategoryTotal> Totals { get; private set; } = [];

    public decimal TotalExpenses { get; private set; }

    public decimal TotalIncomes { get; private set; }

    public decimal TotalBalance => TotalIncomes - TotalExpenses;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? year, int? categoryId, CancellationToken ct)
    {
        var page = await movements.GetClassifiedAsync(year, categoryId, ct);
        Years = page.Years;
        Year = page.Year;
        CategoryId = page.CategoryId;
        Categories = page.Categories;
        Rows = page.Rows;
        Totals = page.Totals;
        TotalExpenses = page.TotalExpenses;
        TotalIncomes = page.TotalIncomes;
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
}
