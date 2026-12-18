using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Puerto de salida de los roles de los socios, para asignarlos y para la
// regla de «no dejar la instalación sin administradores». Los cambios se
// guardan con IUnitOfWork. La ficha y su historial van por
// IMemberRepository (tarea 272).
public interface IMemberRoleRepository
{
    // Cierto cuando el socio tiene el rol Admin, esté activo o no.
    Task<bool> IsAdminAsync(int memberId, CancellationToken ct = default);

    // Cierto cuando algún otro socio activo tiene el rol Admin.
    Task<bool> AnyOtherActiveAdminAsync(int memberId, CancellationToken ct = default);

    void Add(MemberRole role);

    void Remove(MemberRole role);
}
