using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Resultado del alta: el código de error y, si se creó, el id de la cuenta.
// La API lo usa para responder 201 con la ubicación del recurso; la página
// solo necesita el código y sigue usando CreateAsync.
public sealed record SystemAccountCreation(SystemAccountError Error, int? MemberId);

// Acciones de las cuentas técnicas desde Ajustes → Roles. La lógica vive en
// SystemAccountService (módulo de socios) y este servicio solo la expone sin
// que la página reciba AsociaDbContext. Devuelve los mismos códigos de
// SystemAccountError para que la página los traduzca.
public interface ISystemAccountManagementService
{
    // Alta con nombre y email. EmailTaken si la dirección ya es de cualquier
    // cuenta o socio.
    Task<SystemAccountError> CreateAsync(
        string? firstName, string? email, CancellationToken ct = default);

    // La misma alta, con el id creado para que la API pueda devolverlo.
    Task<SystemAccountCreation> CreateAccountAsync(
        string? firstName, string? email, CancellationToken ct = default);

    // Activa o desactiva el acceso. No deja la instalación sin ningún
    // administrador activo ni permite desactivar la propia cuenta.
    Task<SystemAccountError> SetActiveAsync(
        int memberId, bool active, int? currentMemberId, CancellationToken ct = default);

    // Borra la cuenta solo si no ha dejado rastro en la contabilidad ni en
    // la auditoría.
    Task<SystemAccountError> DeleteAsync(
        int memberId, int? currentMemberId, CancellationToken ct = default);
}
