using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Settings;

public sealed class EfMemberRoleRepository(AsociaDbContext db) : IMemberRoleRepository
{
    public Task<Member?> FindActiveMemberWithRolesAsync(int memberId, CancellationToken ct = default) =>
        db.Members
            .Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == memberId && m.LeftOn == null, ct);

    public Task<bool> IsAdminAsync(int memberId, CancellationToken ct = default) =>
        db.MemberRoles.AnyAsync(r => r.MemberId == memberId && r.Role == AppRole.Admin, ct);

    public Task<bool> AnyOtherActiveAdminAsync(int memberId, CancellationToken ct = default) =>
        db.MemberRoles.AnyAsync(
            r => r.Role == AppRole.Admin
                && r.MemberId != memberId
                && db.Members.Any(m => m.Id == r.MemberId && m.LeftOn == null),
            ct);

    public void Add(MemberRole role) => db.MemberRoles.Add(role);

    public void Remove(MemberRole role) => db.MemberRoles.Remove(role);

    public void AddHistoryEntry(MemberHistoryEntry entry) => db.MemberHistoryEntries.Add(entry);
}
