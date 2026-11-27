using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Settings;

public sealed class RoleAssignmentService(AsociaDbContext db, TimeProvider timeProvider) : IRoleAssignmentService
{
    public async Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct = default)
    {
        var isAdmin = await db.MemberRoles
            .AnyAsync(r => r.MemberId == memberId && r.Role == AppRole.Admin, ct);
        if (!isAdmin)
        {
            return false;
        }

        return !await db.MemberRoles.AnyAsync(
            r => r.Role == AppRole.Admin
                && r.MemberId != memberId
                && db.Members.Any(m => m.Id == r.MemberId && m.LeftOn == null),
            ct);
    }

    public async Task<RoleAssignmentResult> SetRolesAsync(
        int memberId,
        IReadOnlyCollection<AppRole> roles,
        int? byMemberId,
        CancellationToken ct = default)
    {
        var wanted = roles.Distinct().OrderBy(role => role).ToList();

        // La comprobacion de «ultimo administrador» y la escritura van en la
        // misma transaccion de escritura, que empieza antes de contar. Con
        // BEGIN IMMEDIATE, dos cambios de roles simultaneos se serializan y
        // no pueden quitar cada uno a un administrador distinto.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var member = await db.Members
            .Include(m => m.Roles)
            .SingleOrDefaultAsync(m => m.Id == memberId && m.LeftOn == null, ct);
        if (member is null)
        {
            return RoleAssignmentResult.MemberNotFound;
        }

        if (member.Roles.Any(r => r.Role == AppRole.Admin)
            && !wanted.Contains(AppRole.Admin)
            && await IsLastActiveAdminAsync(memberId, ct))
        {
            return RoleAssignmentResult.LastAdmin;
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
            ByMemberId = byMemberId,
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return RoleAssignmentResult.Ok;
    }
}
