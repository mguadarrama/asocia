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

[Authorize(Policy = Policies.Board)]
public sealed class DetailsModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IStringLocalizer<MembersText> text) : PageModel
{
    public Member? Member { get; private set; }

    public List<MemberHistoryEntry> History { get; private set; } = [];

    public bool IsMinor { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public string LeaveReasonText =>
        Member?.LeaveReason is null ? "" : text[$"LeaveReason_{Member.LeaveReason}"].Value;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        History = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == id)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IsMinor = Member.IsMinorOn(today);
        return Page();
    }
}
