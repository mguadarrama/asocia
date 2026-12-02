namespace Asocia.Core.Members;

// Escrituras del registro de socios. Las paginas validan el formulario,
// llaman aqui y presentan el resultado; otros modulos (cuotas, login)
// reutilizan estos metodos en lugar de tocar Member a mano.
public interface IMemberRegistryService
{
    // Da de alta al socio con su entrada Joined en el historial.
    // Lanza MemberValidationException si incumple alguna regla.
    Task<Member> CreateAsync(Member member, CancellationToken ct = default);

    // Aplica los datos y devuelve los nombres de los campos cambiados
    // (entrada DataChanged, sin valores). Sin cambios no hay entrada.
    // El email es la llave del login: cambiar el de un socio con algun rol
    // exige actorIsAdmin = true (EmailRequiresAdmin si no).
    Task<IReadOnlyList<string>> UpdateAsync(
        int memberId,
        Member values,
        CancellationToken ct = default,
        bool actorIsAdmin = false);

    // Baja logica: fija fecha y motivo, renueva el SecurityStamp (el
    // socio pierde la sesion) y deja la entrada Left. Devuelve null si
    // la baja se hace, o el codigo de error si se rechaza: un socio con
    // rol Admin no puede darse de baja si es el ultimo administrador
    // activo (LastActiveAdmin). Es un resultado y no una excepcion porque
    // lo decide el servicio con una consulta, no el formulario. Una cuenta
    // tecnica devuelve SystemAccount: no se da de baja desde el registro.
    Task<MemberRuleCode?> LeaveAsync(int memberId, DateOnly leftOn, LeaveReason reason, CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de baja.
    Task<MemberRuleCode?> LeaveAsync(MemberLeaveCommand command, CancellationToken ct = default);

    // Corrige la fecha y el motivo de una baja ya hecha. Solo vale para
    // socios de baja; la fecha no puede ser anterior al alta. Deja la
    // entrada LeaveUpdated con las fechas y el motivo. Si la nueva fecha
    // adelanta la baja, anula los cargos mensuales posteriores que no
    // tengan ningun pago. Lanza MemberValidationException si incumple
    // alguna regla (AlreadyActive si el socio esta de alta).
    Task UpdateLeaveAsync(int memberId, DateOnly leftOn, LeaveReason reason, CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de corrección.
    Task UpdateLeaveAsync(MemberLeaveUpdateCommand command, CancellationToken ct = default);

    // Reingreso: conserva el numero, renueva la fecha de alta y deja
    // la entrada Rejoined.
    Task RejoinAsync(int memberId, DateOnly joinedOn, CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de reingreso.
    Task RejoinAsync(MemberRejoinCommand command, CancellationToken ct = default);

    // Si la ficha cumple las condiciones para convertirse en cuenta técnica
    // (rol Admin, sin cuotas, pagos ni apuntes).
    Task<bool> CanConvertToSystemAccountAsync(
        int memberId, CancellationToken ct = default);

    // Convierte un socio en cuenta técnica. Devuelve el motivo si no se
    // puede (NotAdmin, MemberHasData, NotFound...).
    Task<SystemAccountError> ConvertToSystemAccountAsync(
        int memberId, CancellationToken ct = default);

    // Primera fase de la importacion: valida sin guardar nada.
    Task<MemberImportPreview> PreviewImportAsync(string content, CancellationToken ct = default);

    // Segunda fase: inserta todas las filas validas en una transaccion.
    // Devuelve cuantos socios ha importado.
    Task<int> CommitImportAsync(MemberImportPreview preview, CancellationToken ct = default);
}
