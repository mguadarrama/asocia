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
public sealed class RejoinModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? NewJoinedOn { get; set; }

    public Member? Member { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        NewJoinedOn ??= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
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

        if (NewJoinedOn is null)
        {
            ModelState.AddModelError(nameof(NewJoinedOn), text["Val_Required"]);
        }
        else if (NewJoinedOn.Value > today)
        {
            ModelState.AddModelError(nameof(NewJoinedOn), text["Val_JoinedFuture"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        // El numero de socio se conserva; solo se renueva la fecha de alta.
        member.JoinedOn = NewJoinedOn!.Value;
        member.LeftOn = null;
        member.LeaveReason = null;
        member.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Rejoined,
            Details = NewJoinedOn!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(ct);

        return RedirectToPage("Details", new { id = member.Id });
    }
}
