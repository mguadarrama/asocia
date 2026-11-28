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

// Reglas aprendidas. Se pueden cambiar de categoria y borrar: no son datos
// del banco, solo ayudas para clasificar la proxima vez.
[Authorize(Policy = Policies.Treasury)]
public sealed class RulesModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public List<RuleRow> Rules { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostChangeCategoryAsync(
        int id, int categoryId, CancellationToken ct)
    {
        var rule = await db.CategoryRules
            .Include(r => r.Category)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        var category = await db.LedgerCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == categoryId, ct);

        if (rule is null || category is null)
        {
            ErrorMessage = L["Classify_Error_NotFound"];
            return RedirectToPage("/Ledger/Rules");
        }

        // Una regla de gastos no puede apuntar a una categoria de ingresos
        // (ni al reves): la categoria tiene que ser del tipo aprendido o de
        // traspaso, que vale para los dos signos. Una regla de traspaso
        // puede pasar a gasto o a ingreso.
        if (rule.Category is not null
            && rule.Category.Kind != LedgerCategoryKind.Transfer
            && category.Kind != rule.Category.Kind
            && category.Kind != LedgerCategoryKind.Transfer)
        {
            ErrorMessage = L["Classify_Error_KindMismatch"];
            return RedirectToPage("/Ledger/Rules");
        }

        if (!category.IsActive)
        {
            ErrorMessage = L["Classify_Error_Inactive"];
            return RedirectToPage("/Ledger/Rules");
        }

        rule.CategoryId = category.Id;
        await db.SaveChangesAsync(ct);
        StatusMessage = L["Rules_Changed"];
        return RedirectToPage("/Ledger/Rules");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken ct)
    {
        var rule = await db.CategoryRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is not null)
        {
            db.CategoryRules.Remove(rule);
            await db.SaveChangesAsync(ct);
            StatusMessage = L["Rules_Deleted"];
        }

        return RedirectToPage("/Ledger/Rules");
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        var rules = await db.CategoryRules
            .AsNoTracking()
            .Include(r => r.Category)
            .OrderBy(r => r.MovementKey)
            .ThenBy(r => r.DetailsKey)
            .ToListAsync(ct);

        Rules = rules
            .Select(rule => new RuleRow(
                rule,
                rule.Category is null
                    ? []
                    : categories
                        .Where(c => rule.Category.Kind == LedgerCategoryKind.Transfer
                            || c.Kind == rule.Category.Kind
                            || c.Kind == LedgerCategoryKind.Transfer)
                        .ToList()))
            .ToList();
    }

    public sealed record RuleRow(CategoryRule Rule, List<LedgerCategory> Categories);
}
