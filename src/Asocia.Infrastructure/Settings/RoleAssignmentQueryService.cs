using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Settings;

// Lecturas de Ajustes → Roles con proyecciones de EF, sin repositorios.
public sealed class RoleAssignmentQueryService(AsociaDbContext db) : IRoleAssignmentQueryService
{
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
