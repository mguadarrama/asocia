using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Auth;

// Datos del inicio de sesion: LastLoginAtUtc y roles. Usa el DbContext del
// scope, el mismo con el que MagicLinkService ha consumido el token, asi que
// el socio llega ya seguido por EF Core.
public sealed class MemberLoginService(AsociaDbContext db, TimeProvider time) : IMemberLoginService
{
    public async Task<IReadOnlyList<AppRole>> RecordLoginAsync(
        Member member, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (db.Entry(member).State == EntityState.Detached)
        {
            db.Members.Attach(member);
        }

        member.LastLoginAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        var roles = await db.MemberRoles
            .Where(r => r.MemberId == member.Id)
            .Select(r => r.Role)
            .ToListAsync(ct);
        return Sort(roles);
    }

    public async Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default)
    {
        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (member is null)
        {
            return null;
        }

        return new SignedInMember(member, Sort(member.Roles.Select(r => r.Role)));
    }

    private static IReadOnlyList<AppRole> Sort(IEnumerable<AppRole> roles) =>
        roles.OrderBy(r => r).ToList();
}
