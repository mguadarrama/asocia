using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Categories;

// Edicion de una categoria. El tipo no se cambia: las reglas y los
// movimientos ya clasificados dejarian de cuadrar.
[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(
    ILedgerCategoryService categories,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CategoryInput Input { get; set; } = new();

    public LedgerCategoryItem? Category { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var category = await categories.GetAsync(id, ct);
        if (category is null)
        {
            return NotFound();
        }

        Category = category;
        Input = new CategoryInput
        {
            Name = category.Name,
            Kind = category.Kind,
            SortOrder = category.SortOrder,
            IsActive = category.IsActive,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var category = await categories.GetAsync(id, ct);
        if (category is null)
        {
            return NotFound();
        }

        Category = category;
        try
        {
            await categories.UpdateAsync(
                id, new LedgerCategoryUpdateCommand(Input.Name, Input.SortOrder, Input.IsActive), ct);
        }
        catch (LedgerCategoryException ex)
        {
            ModelState.AddModelError(string.Empty, Text(ex.Code));
            return Page();
        }

        StatusMessage = L["Categories_Updated"];
        return RedirectToPage("/Ledger/Categories/Index");
    }

    private string Text(LedgerCategoryErrorCode code) => code switch
    {
        LedgerCategoryErrorCode.NotFound => L["Classify_Error_NotFound"],
        LedgerCategoryErrorCode.NameRequired => L["Error_NameRequired"],
        LedgerCategoryErrorCode.NameTooLong => L["Error_NameTooLong"],
        _ => L["Error_NameDuplicate"],
    };
}
