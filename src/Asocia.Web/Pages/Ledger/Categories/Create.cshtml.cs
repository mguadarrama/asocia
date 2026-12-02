using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Categories;

// Alta de una categoria. Las reglas de nombre y el duplicado los valida el
// servicio; la pagina traduce su codigo al texto que ya existia.
[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(
    ILedgerCategoryService categories,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CategoryInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Input.Kind = LedgerCategoryKind.Expense;
        Input.IsActive = true;
        Input.SortOrder = await categories.GetNextSortOrderAsync(Input.Kind, ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await categories.CreateAsync(new LedgerCategoryCommand(
                Input.Name, Input.Kind, Input.SortOrder, Input.IsActive), ct);
        }
        catch (LedgerCategoryException ex)
        {
            ModelState.AddModelError(string.Empty, Text(ex.Code));
            return Page();
        }

        StatusMessage = L["Categories_Created"];
        return RedirectToPage("/Ledger/Categories/Index");
    }

    private string Text(LedgerCategoryErrorCode code) => code switch
    {
        LedgerCategoryErrorCode.NameRequired => L["Error_NameRequired"],
        LedgerCategoryErrorCode.NameTooLong => L["Error_NameTooLong"],
        _ => L["Error_NameDuplicate"],
    };
}
