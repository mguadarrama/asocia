using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Cuotas y pagos de un socio. La ficha de socios (tarea 012) no se toca;
// esta pagina la reutilizara la fase 3 para el area del socio.
[Authorize(Policy = Policies.Treasury)]
public sealed class ByMemberModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public Member? Member { get; private set; }

    public List<ChargeRow> Rows { get; private set; } = [];

    public decimal TotalPending { get; private set; }

    public async Task<IActionResult> OnGetAsync(int memberId, CancellationToken ct)
    {
        Member = await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (Member is null)
        {
            return NotFound();
        }

        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            .Where(c => c.MemberId == memberId)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        Rows = charges.Select(c => ChargePresentation.ToRow(c, today)).ToList();
        TotalPending = Rows
            .Where(r => r.Status is not Core.Fees.FeeChargeStatus.Cancelled)
            .Sum(r => r.Pending);
        return Page();
    }
}
