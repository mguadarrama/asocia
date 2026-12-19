using Asocia.Core.Common;
using Asocia.Core.Members;

namespace Asocia.Core.Auth;

// Datos del inicio de sesión: LastLoginAtUtc y roles. Carga la ficha con
// seguimiento (la misma instancia que MagicLinkService ya ha cargado en el
// scope, si la hay), la marca y la guarda con IUnitOfWork.
public sealed class MemberLoginService(
    IMemberRepository members,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IMemberLoginService
{
    public async Task<IReadOnlyList<AppRole>> RecordLoginAsync(
        Member member, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);

        var tracked = await members.FindWithRolesAsync(member.Id, ct);
        if (tracked is null)
        {
            return [];
        }

        var now = time.GetUtcNow().UtcDateTime;
        tracked.LastLoginAtUtc = now;
        if (!ReferenceEquals(tracked, member))
        {
            member.LastLoginAtUtc = now;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return Sort(tracked.Roles.Select(r => r.Role));
    }

    public async Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default)
    {
        var member = await members.FindWithRolesUntrackedAsync(memberId, ct);
        if (member is null)
        {
            return null;
        }

        return new SignedInMember(member, Sort(member.Roles.Select(r => r.Role)));
    }

    private static IReadOnlyList<AppRole> Sort(IEnumerable<AppRole> roles) =>
        roles.OrderBy(r => r).ToList();
}
