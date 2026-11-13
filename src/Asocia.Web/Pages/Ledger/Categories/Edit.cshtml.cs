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

[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CategoryInput Input { get; set; } = new();

    public LedgerCategory? Category { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var category = await db.LedgerCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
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
        var category = await db.LedgerCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
        {
            return NotFound();
        }

        Category = category;
        var name = (Input.Name ?? "").Trim();
        if (name.Length == 0)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameRequired"]);
        }
        else if (name.Length > 100)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameTooLong"]);
        }
        else if (await db.LedgerCategories.AnyAsync(c => c.Id != id && c.Name == name, ct))
        {
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        // El tipo no se cambia: las reglas y los movimientos ya clasificados
        // dejarian de cuadrar.
        category.Name = name;
        category.SortOrder = Input.SortOrder;
        category.IsActive = Input.IsActive;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
            return Page();
        }

        StatusMessage = L["Categories_Updated"];
        return RedirectToPage("/Ledger/Categories/Index");
    }
}
