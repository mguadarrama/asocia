using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

[Authorize(Policy = Policies.Admin)]
public sealed class RolesModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    ICurrentMember current,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty]
    public int MemberId { get; set; }

    [BindProperty]
    public List<string> SelectedRoles { get; set; } = [];

    public List<Row> Members { get; private set; } = [];

    [TempData]
    public bool Saved { get; set; }

    public sealed class Row
    {
        public int MemberId { get; set; }

        public int MemberNumber { get; set; }

        public string FullName { get; set; } = "";

        public string? Email { get; set; }

        public bool Treasurer { get; set; }

        public bool Secretary { get; set; }

        public bool President { get; set; }

        public bool Admin { get; set; }
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Members = await LoadAsync(Q, ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var wanted = SelectedRoles
            .Select(name => Enum.TryParse<AppRole>(name, out var role) ? role : (AppRole?)null)
            .Where(role => role.HasValue)
            .Select(role => role!.Value)
            .Distinct()
            .OrderBy(role => role)
            .ToList();

        var member = await db.Members
            .Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == MemberId && m.LeftOn == null, ct);

        if (member is null)
        {
            ModelState.AddModelError(string.Empty, localizer["Roles_Member_NotFound"]);
            Members = await LoadAsync(Q, ct);
            return Page();
        }

        var hadAdmin = member.Roles.Any(r => r.Role == AppRole.Admin);
        if (hadAdmin && !wanted.Contains(AppRole.Admin))
        {
            var otherAdmins = await db.MemberRoles
                .AnyAsync(r => r.Role == AppRole.Admin && r.MemberId != member.Id
                    && db.Members.Any(m => m.Id == r.MemberId && m.LeftOn == null), ct);
            if (!otherAdmins)
            {
                ModelState.AddModelError(string.Empty, localizer["Roles_LastAdmin_Error"]);
                Members = await LoadAsync(Q, ct);
                return Page();
            }
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var existing in member.Roles.ToList())
        {
            if (!wanted.Contains(existing.Role))
            {
                db.MemberRoles.Remove(existing);
            }
        }

        foreach (var role in wanted)
        {
            if (member.Roles.All(r => r.Role != role))
            {
                db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = role });
            }
        }

        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.UpdatedAtUtc = now;
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.RolesChanged,
            Details = "Roles: " + (wanted.Count == 0 ? "-" : string.Join(", ", wanted)),
            ByMemberId = current.MemberId,
        });

        await db.SaveChangesAsync(ct);

        Saved = true;
        return RedirectToPage(new { q = Q });
    }

    private async Task<List<Row>> LoadAsync(string? query, CancellationToken ct)
    {
        var term = query?.Trim();
        var members = db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .Where(m => m.LeftOn == null);

        if (!string.IsNullOrEmpty(term))
        {
            var number = int.TryParse(term, out var parsed) ? parsed : (int?)null;
            var pattern = LikePattern(term);
            members = members.Where(m =>
                EF.Functions.Like(m.FirstName + " " + m.LastName, pattern, "\\")
                || (m.Email != null && EF.Functions.Like(m.Email, pattern, "\\"))
                || (number != null && m.MemberNumber == number));
        }
        else
        {
            members = members.Where(m => m.Roles.Any());
        }

        return await members
            .OrderBy(m => m.LastName)
            .ThenBy(m => m.FirstName)
            .Select(m => new Row
            {
                MemberId = m.Id,
                MemberNumber = m.MemberNumber,
                FullName = m.FirstName + " " + m.LastName,
                Email = m.Email,
                Treasurer = m.Roles.Any(r => r.Role == AppRole.Treasurer),
                Secretary = m.Roles.Any(r => r.Role == AppRole.Secretary),
                President = m.Roles.Any(r => r.Role == AppRole.President),
                Admin = m.Roles.Any(r => r.Role == AppRole.Admin),
            })
            .ToListAsync(ct);
    }

    // LIKE de SQLite no distingue mayúsculas en ASCII. Se escapan los
    // comodines para que busquen su propio carácter.
    private static string LikePattern(string term) =>
        "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
