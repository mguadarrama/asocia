using Asocia.Core.Common;
using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Caso de uso de los roles de los socios. Las listas de Ajustes → Roles son
// lecturas y van por IRoleAssignmentQueryService (EF en Infrastructure).
//
// El registro de socios llama a IsLastActiveAdminAsync dentro de su propia
// transacción: los dos comparten el AsociaDbContext del scope a través de
// los adaptadores, así que la consulta va dentro de esa transacción.
public sealed class RoleAssignmentService(
    IMemberRoleRepository roleRepository,
    IMemberRepository memberRepository,
    IUnitOfWork unitOfWork,
    IRoleAssignmentQueryService queries,
    TimeProvider timeProvider) : IRoleAssignmentService
{
    public async Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct = default)
    {
        if (!await roleRepository.IsAdminAsync(memberId, ct))
        {
            return false;
        }

        return !await roleRepository.AnyOtherActiveAdminAsync(memberId, ct);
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
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var member = await memberRepository.FindActiveMemberWithRolesAsync(memberId, ct);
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
                roleRepository.Remove(existing);
            }
        }

        foreach (var role in wanted)
        {
            if (member.Roles.All(r => r.Role != role))
            {
                roleRepository.Add(new MemberRole { MemberId = member.Id, Role = role });
            }
        }

        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.UpdatedAtUtc = now;
        memberRepository.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.RolesChanged,
            Details = "Roles: " + (wanted.Count == 0 ? "-" : string.Join(", ", wanted)),
            ByMemberId = byMemberId,
        });

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return RoleAssignmentResult.Ok;
    }

    public Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(
        string? query, CancellationToken ct = default) =>
        queries.ListRoleHoldersAsync(query, ct);

    public Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default) =>
        queries.ListSystemAccountsAsync(viewerMemberId, ct);
}
