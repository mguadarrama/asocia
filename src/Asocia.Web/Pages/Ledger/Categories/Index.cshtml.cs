using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Categories;

// Listado de categorias propias de la asociacion. La pagina solo pide la
// lista al servicio y activa o desactiva; no se borran nunca.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    ILedgerCategoryService categories,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public IReadOnlyList<LedgerCategoryItem> Categories { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) =>
        Categories = await categories.ListAsync(ct);

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, CancellationToken ct)
    {
        if (await categories.ToggleActiveAsync(id, ct))
        {
            StatusMessage = L["Categories_Toggled"];
        }

        return RedirectToPage("/Ledger/Categories/Index");
    }
}
