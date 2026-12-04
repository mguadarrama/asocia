namespace Asocia.Core.Members;

// Comandos de las acciones del registro de socios. La página recoge el
// formulario, construye el comando y llama al servicio; las reglas y la
// transacción viven en el servicio.

// Alta de un socio. SendInvitation encola el aviso de acceso cuando el alta
// termina (si el socio tiene email).
public sealed record MemberRegistrationCommand(Member Member, bool SendInvitation);

// Edición de la ficha. ActorIsBoard decide si se puede cambiar el email de
// un socio con cargo (el flag sale de la sesión, nunca del formulario).
// SendInvitation solo invita cuando el email ha cambiado. ByMemberId es
// quien hace el cambio, para que el historial lo guarde.
public sealed record MemberUpdateCommand(
    int MemberId,
    Member Values,
    bool SendInvitation,
    bool ActorIsBoard,
    int? ByMemberId = null);

// Baja lógica: fecha y motivo. Devuelve el código de error si la rechaza.
public sealed record MemberLeaveCommand(int MemberId, DateOnly LeftOn, LeaveReason Reason);

// Corrección de la fecha y el motivo de una baja ya hecha.
public sealed record MemberLeaveUpdateCommand(
    int MemberId, DateOnly LeftOn, LeaveReason Reason);

// Reingreso de un exsocio conservando su número.
public sealed record MemberRejoinCommand(int MemberId, DateOnly JoinedOn);

// Anonimización de un exsocio (RGPD). Confirmation es el número de socio
// que escribe quien anonimiza para confirmar: el servicio lo revalida
// porque el POST se puede manipular.
public sealed record MemberAnonymizationCommand(
    int MemberId,
    int AdminMemberId,
    bool AtMemberRequest,
    string? Confirmation);
