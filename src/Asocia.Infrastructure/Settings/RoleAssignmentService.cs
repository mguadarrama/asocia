using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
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

        // Una cuenta técnica solo puede administrar: los cargos de la Junta
        // los tienen que ocupar socios.
        if (member.IsSystemAccount
            && (wanted.Count != 1 || wanted[0] != AppRole.Admin))
        {
            return RoleAssignmentResult.SystemAccountOnlyAdmin;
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

    public async Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(
        string? query, CancellationToken ct = default)
    {
        var term = query?.Trim();
        var members = db.Members
            .AsNoTracking()
            .OnlyRealMembers()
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
            .Select(m => new RoleHolderRow(
                m.Id,
                m.MemberNumber,
                m.FirstName + " " + m.LastName,
                m.Email,
                m.Roles.Any(r => r.Role == AppRole.Treasurer),
                m.Roles.Any(r => r.Role == AppRole.Secretary),
                m.Roles.Any(r => r.Role == AppRole.President),
                m.Roles.Any(r => r.Role == AppRole.Admin)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default)
    {
        var accounts = await db.Members
            .AsNoTracking()
            .OnlySystemAccounts()
            .OrderBy(m => m.FirstName)
            .ThenBy(m => m.LastName)
            .ThenBy(m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.FirstName,
                m.LastName,
                m.Email,
                m.LastLoginAtUtc,
                m.IsActive,
            })
            .ToListAsync(ct);

        return accounts
            .Select(m => new SystemAccountRow(
                m.Id,
                $"{m.FirstName} {m.LastName}".Trim(),
                m.Email,
                m.LastLoginAtUtc,
                m.IsActive,
                viewerMemberId is { } viewer && m.Id == viewer))
            .ToList();
    }

    // LIKE de SQLite no distingue mayúsculas en ASCII. Se escapan los
    // comodines para que busquen su propio carácter.
    private static string LikePattern(string term) =>
        "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
