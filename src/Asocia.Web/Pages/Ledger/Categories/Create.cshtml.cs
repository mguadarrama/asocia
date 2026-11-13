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
public sealed class CreateModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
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
        Input.SortOrder = await NextSortOrderAsync(Input.Kind, ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var name = (Input.Name ?? "").Trim();
        if (name.Length == 0)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameRequired"]);
        }
        else if (name.Length > 100)
        {
            ModelState.AddModelError(string.Empty, L["Error_NameTooLong"]);
        }
        else if (await db.LedgerCategories.AnyAsync(c => c.Name == name, ct))
        {
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var category = new LedgerCategory
        {
            Name = name,
            Kind = Input.Kind,
            SortOrder = Input.SortOrder,
            IsActive = Input.IsActive,
        };
        db.LedgerCategories.Add(category);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Carrera con otra alta del mismo nombre: el indice unico manda.
            ModelState.AddModelError(string.Empty, L["Error_NameDuplicate"]);
            return Page();
        }

        StatusMessage = L["Categories_Created"];
        return RedirectToPage("/Ledger/Categories/Index");
    }

    private async Task<int> NextSortOrderAsync(LedgerCategoryKind kind, CancellationToken ct)
    {
        var max = await db.LedgerCategories
            .Where(c => c.Kind == kind)
            .Select(c => (int?)c.SortOrder)
            .MaxAsync(ct);
        return (max ?? 0) + 10;
    }
}
