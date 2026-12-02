using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger;

// Reglas aprendidas. Se pueden cambiar de categoria y borrar: no son datos
// del banco, solo ayudas para clasificar la proxima vez. La pagina pide la
// lista y los cambios al servicio de categorizacion.
[Authorize(Policy = Policies.Treasury)]
public sealed class RulesModel(
    ICategorizationService categorization,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public IReadOnlyList<CategoryRuleRow> Rules { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) =>
        Rules = await categorization.GetRulesAsync(ct);

    public async Task<IActionResult> OnPostChangeCategoryAsync(
        int id, int categoryId, CancellationToken ct)
    {
        try
        {
            await categorization.ChangeRuleCategoryAsync(id, categoryId, ct);
        }
        catch (CategorizationException ex)
        {
            ErrorMessage = FriendlyError(ex);
            return RedirectToPage("/Ledger/Rules");
        }

        StatusMessage = L["Rules_Changed"];
        return RedirectToPage("/Ledger/Rules");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken ct)
    {
        if (await categorization.DeleteRuleAsync(id, ct))
        {
            StatusMessage = L["Rules_Deleted"];
        }

        return RedirectToPage("/Ledger/Rules");
    }

    private string FriendlyError(CategorizationException ex) => ex.Code switch
    {
        CategorizationErrorCode.CategoryKindMismatch => L["Classify_Error_KindMismatch"],
        CategorizationErrorCode.CategoryInactive => L["Classify_Error_Inactive"],
        _ => L["Classify_Error_NotFound"],
    };
}
