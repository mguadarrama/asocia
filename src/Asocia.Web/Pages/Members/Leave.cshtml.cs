using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class LeaveModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? LeftOn { get; set; }

    [BindProperty]
    public LeaveReason? LeaveReason { get; set; }

    public Member? Member { get; private set; }

    // Meses posteriores sin pagos que se anularán al confirmar la baja. Los
    // que ya tienen pagos se quedan, y la página lo avisa.
    public int ChargesToCancel { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        LeftOn ??= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var leaveMonth = new DateOnly(LeftOn.Value.Year, LeftOn.Value.Month, 1);
        ChargesToCancel = await db.FeeCharges.CountAsync(
            c => c.MemberId == id
                && c.IsRecurring
                && c.CancelledAtUtc == null
                && c.PeriodStart != null
                && c.PeriodStart > leaveMonth
                && !c.Payments.Any(),
            ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        Member = member;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        if (LeftOn is null)
        {
            ModelState.AddModelError(nameof(LeftOn), text["Val_Required"]);
        }
        else if (LeftOn.Value > today)
        {
            ModelState.AddModelError(nameof(LeftOn), text["Val_LeftFuture"]);
        }
        else if (LeftOn.Value < member.JoinedOn)
        {
            ModelState.AddModelError(nameof(LeftOn), text["Val_LeftBeforeJoined"]);
        }

        if (LeaveReason is null)
        {
            ModelState.AddModelError(nameof(LeaveReason), text["Val_LeaveReasonRequired"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var error = await registry.LeaveAsync(id, LeftOn!.Value, LeaveReason!.Value, ct);
            if (error is { } code)
            {
                ModelState.AddModelError(
                    string.Empty,
                    MemberViolationText.ForForm(new(string.Empty, code), text));
                return Page();
            }
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "", text, ModelState);
            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        return RedirectToPage("Details", new { id });
    }
}
