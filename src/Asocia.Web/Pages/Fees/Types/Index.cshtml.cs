using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(AsociaDbContext db, IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public bool ShowAll { get; private set; }

    public List<FeeType> FeeTypes { get; private set; } = [];

    public async Task OnGetAsync(string? show, CancellationToken cancellationToken)
    {
        ShowAll = IsShowAll(show);
        FeeTypes = await ListAsync(ShowAll, cancellationToken);
    }

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, string? show, CancellationToken cancellationToken)
    {
        var feeType = await db.FeeTypes.FindAsync([id], cancellationToken);
        if (feeType is not null)
        {
            feeType.IsActive = !feeType.IsActive;
            await db.SaveChangesAsync(cancellationToken);
        }

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, string? show, CancellationToken cancellationToken)
    {
        var feeType = await db.FeeTypes.FindAsync([id], cancellationToken);
        if (feeType is not null)
        {
            var hasCharges = await db.FeeCharges.AnyAsync(c => c.FeeTypeId == id, cancellationToken);
            if (hasCharges)
            {
                ShowAll = IsShowAll(show);
                FeeTypes = await ListAsync(ShowAll, cancellationToken);
                ModelState.AddModelError(string.Empty, L["Error_DeleteWithCharges"]);
                return Page();
            }

            db.FeeTypes.Remove(feeType);
            await db.SaveChangesAsync(cancellationToken);
        }

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    private async Task<List<FeeType>> ListAsync(bool showAll, CancellationToken cancellationToken)
    {
        var query = db.FeeTypes.AsNoTracking().OrderBy(t => t.Name);
        return showAll
            ? await query.ToListAsync(cancellationToken)
            : await query.Where(t => t.IsActive).ToListAsync(cancellationToken);
    }

    private static bool IsShowAll(string? show) =>
        string.Equals(show, "all", StringComparison.OrdinalIgnoreCase);
}
