using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Resultado de asignar roles a un socio.
public enum RoleAssignmentResult
{
    Ok,
    MemberNotFound,
    LastAdmin,
}

// Asigna los permisos (roles) de un socio. La lógica que cambia estados va
// en un servicio, no en la página: la reutilizará la baja de socios.
public interface IRoleAssignmentService
{
    // Sustituye los roles del socio por los indicados. Cambia su
    // SecurityStamp y añade una entrada RolesChanged a su historial.
    // No deja a la asociación sin administradores: quitar el rol Admin al
    // último administrador activo devuelve LastAdmin sin cambiar nada.
    Task<RoleAssignmentResult> SetRolesAsync(
        int memberId,
        IReadOnlyCollection<AppRole> roles,
        int? byMemberId,
        CancellationToken ct = default);

    // Cierto cuando el socio es el único administrador activo.
    Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct = default);
}
