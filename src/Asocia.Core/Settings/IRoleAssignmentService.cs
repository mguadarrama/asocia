using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Resultado de asignar roles a un socio.
public enum RoleAssignmentResult
{
    Ok,
    MemberNotFound,
    LastAdmin,

    // Una cuenta técnica solo puede administrar: los cargos de la Junta los
    // tienen que ocupar socios.
    SystemAccountOnlyAdmin,
}

// Fila de la lista de socios con cargos. Sin entidad de EF.
public sealed record RoleHolderRow(
    int MemberId,
    int? MemberNumber,
    string FullName,
    string? Email,
    bool Treasurer,
    bool Secretary,
    bool President,
    bool Admin);

// Fila de la sección aparte de cuentas técnicas. IsSelf marca la cuenta con
// la que se está actuando, que no puede desactivarse ni borrarse.
public sealed record SystemAccountRow(
    int MemberId,
    string FullName,
    string? Email,
    DateTime? LastLoginAtUtc,
    bool IsActive,
    bool IsSelf);

// Lecturas y acciones de los permisos (roles) de los socios y de las
// cuentas técnicas. La lógica que cambia estados va en un servicio, no en
// la página: la reutilizará la API y la baja de socios.
public interface IRoleAssignmentService
{
    // Sustituye los roles del socio por los indicados. Cambia su
    // SecurityStamp y añade una entrada RolesChanged a su historial.
    // No deja a la asociación sin administradores: quitar el rol Admin al
    // último administrador activo devuelve LastAdmin sin cambiar nada. Si
    // el destino es una cuenta técnica y no se le deja solo Admin, devuelve
    // SystemAccountOnlyAdmin.
    Task<RoleAssignmentResult> SetRolesAsync(
        int memberId,
        IReadOnlyCollection<AppRole> roles,
        int? byMemberId,
        CancellationToken ct = default);

    // Cierto cuando el socio es el único administrador activo.
    Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct = default);

    // Socios activos con algún rol. Sin búsqueda solo salen los que tienen
    // cargo; con búsqueda, cualquier socio activo que coincida por nombre,
    // email o número. Orden por apellido y nombre.
    Task<IReadOnlyList<RoleHolderRow>> ListRoleHoldersAsync(
        string? query, CancellationToken ct = default);

    // Cuentas técnicas por nombre. IsSelf se calcula con viewerMemberId.
    Task<IReadOnlyList<SystemAccountRow>> ListSystemAccountsAsync(
        int? viewerMemberId, CancellationToken ct = default);
}
