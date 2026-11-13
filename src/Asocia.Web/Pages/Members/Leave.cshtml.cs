using Asocia.Core.Members;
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
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? LeftOn { get; set; }

    [BindProperty]
    public LeaveReason? LeaveReason { get; set; }

    public Member? Member { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        LeftOn ??= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct);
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

        var now = timeProvider.GetUtcNow().UtcDateTime;
        member.LeftOn = LeftOn!.Value;
        member.LeaveReason = LeaveReason!.Value;
        // La baja invalida la sesion del socio.
        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.UpdatedAtUtc = now;

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Left,
            Details = LeaveReason!.Value.ToString(),
        });
        await db.SaveChangesAsync(ct);

        return RedirectToPage("Details", new { id = member.Id });
    }
}
