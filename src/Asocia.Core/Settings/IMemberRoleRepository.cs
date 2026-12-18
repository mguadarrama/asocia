using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Puerto de salida de los roles de los socios, para asignarlos y para la
// regla de «no dejar la instalación sin administradores». Los cambios se
// guardan con IUnitOfWork.
public interface IMemberRoleRepository
{
    // Socio activo (sin fecha de baja) con sus roles cargados y con
    // seguimiento, o null si no existe o ya es baja.
    Task<Member?> FindActiveMemberWithRolesAsync(int memberId, CancellationToken ct = default);

    // Cierto cuando el socio tiene el rol Admin, esté activo o no.
    Task<bool> IsAdminAsync(int memberId, CancellationToken ct = default);

    // Cierto cuando algún otro socio activo tiene el rol Admin.
    Task<bool> AnyOtherActiveAdminAsync(int memberId, CancellationToken ct = default);

    void Add(MemberRole role);

    void Remove(MemberRole role);

    // Entrada del historial del socio que acompaña al cambio de roles.
    // Provisional: cuando Members tenga su repositorio (tarea 272), el
    // historial pasa allí.
    void AddHistoryEntry(MemberHistoryEntry entry);
}
