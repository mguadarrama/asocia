using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IRecurringFeeService recurring,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public bool ShowAll { get; private set; }

    public List<FeeType> FeeTypes { get; private set; } = [];

    // Socios activos sin cuota mensual, para el botón de asignación masiva
    // de cada tipo mensual.
    public int ActiveMembersWithoutFee { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(string? show, CancellationToken cancellationToken)
    {
        ShowAll = IsShowAll(show);
        FeeTypes = await ListAsync(ShowAll, cancellationToken);
        ActiveMembersWithoutFee = await CountWithoutFeeAsync(cancellationToken);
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
                ActiveMembersWithoutFee = await CountWithoutFeeAsync(cancellationToken);
                ModelState.AddModelError(string.Empty, L["Error_DeleteWithCharges"]);
                return Page();
            }

            db.FeeTypes.Remove(feeType);
            await db.SaveChangesAsync(cancellationToken);
        }

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    // Asigna este tipo mensual a todos los socios activos sin cuota mensual
    // y genera sus meses. Es idempotente: solo toca a los que no tienen.
    public async Task<IActionResult> OnPostAssignAsync(int id, string? show, CancellationToken cancellationToken)
    {
        var feeType = await db.FeeTypes.FindAsync([id], cancellationToken);
        if (feeType is null
            || !feeType.IsActive
            || feeType.Kind != FeeKind.Periodic
            || feeType.Period != FeePeriod.Monthly)
        {
            return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
        }

        // Las cuentas técnicas no son socios: no reciben cuotas.
        var members = await db.Members
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null && m.RecurringFeeTypeId == null)
            .ToListAsync(cancellationToken);
        foreach (var member in members)
        {
            member.RecurringFeeTypeId = id;
        }

        await db.SaveChangesAsync(cancellationToken);

        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        await recurring.EnsureChargesAsync(today, cancellationToken);

        StatusMessage = string.Format(L["Types_Assign_Done"], members.Count, feeType.Name);

        return RedirectToPage(new { show = IsShowAll(show) ? "all" : (string?)null });
    }

    private async Task<List<FeeType>> ListAsync(bool showAll, CancellationToken cancellationToken)
    {
        var query = db.FeeTypes.AsNoTracking().OrderBy(t => t.Name);
        return showAll
            ? await query.ToListAsync(cancellationToken)
            : await query.Where(t => t.IsActive).ToListAsync(cancellationToken);
    }

    private async Task<int> CountWithoutFeeAsync(CancellationToken cancellationToken) =>
        await db.Members
            .OnlyRealMembers()
            .CountAsync(m => m.LeftOn == null && m.RecurringFeeTypeId == null, cancellationToken);

    private static bool IsShowAll(string? show) =>
        string.Equals(show, "all", StringComparison.OrdinalIgnoreCase);
}
