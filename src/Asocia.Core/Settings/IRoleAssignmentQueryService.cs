namespace Asocia.Core.Settings;

// Lecturas de Ajustes → Roles, implementadas con EF en Infrastructure
// (proyecciones a records, sin repositorios). IRoleAssignmentService las
// expone tal cual para no cambiar a quien ya lo usa.
public interface IRoleAssignmentQueryService
{
    // Ver IRoleAssignmentService.ListRoleHoldersAsync.
    Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(
        string? query, CancellationToken ct = default);

    // Ver IRoleAssignmentService.ListSystemAccountsAsync.
    Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default);
}
