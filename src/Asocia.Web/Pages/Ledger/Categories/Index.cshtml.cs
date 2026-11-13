using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Categories;

// Listado de categorias propias de la asociacion. No se borran: una
// categoria en uso romperia el historial, asi que solo se activan o
// desactivan (y se reordenan con SortOrder).
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public List<LedgerCategory> Categories { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, CancellationToken ct)
    {
        var category = await db.LedgerCategories.FindAsync([id], ct);
        if (category is not null)
        {
            category.IsActive = !category.IsActive;
            await db.SaveChangesAsync(ct);
            StatusMessage = L["Categories_Toggled"];
        }

        return RedirectToPage("/Ledger/Categories/Index");
    }

    private async Task LoadAsync(CancellationToken ct) =>
        Categories = await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);
}
