namespace Asocia.Core.Members;

// Lo que había en la ficha antes de anonimizarla: con esos textos se buscan
// las copias que la aplicación guardó en otros módulos.
public sealed record MemberErasure(
    int MemberId,
    int? MemberNumber,
    string? OldEmail,
    string OldFullName,
    string? OldAlias,
    DateTime NowUtc);

// Puerto de salida de la anonimización: borra o limpia las copias de los
// datos personales del socio fuera de su ficha, conservando la
// contabilidad. Lo implementa EfMemberPersonalDataEraser sobre el
// AsociaDbContext del scope y trabaja dentro de la transacción del caso de
// uso. Los borrados masivos se ejecutan en el momento; los cambios en
// entidades cargadas se guardan con IUnitOfWork.
//
// Qué limpia: alias de pagador y roles, la cola de emails, las reglas de
// clasificación aprendidas con su nombre o alias, las notas de sus pagos,
// la copia del socio en sus recibos (nombre, NIF y motivo de anulación), la
// descripción de sus apuntes de caja, sus enlaces mágicos sin usar, su
// historial y los detalles antiguos de las anonimizaciones que hizo él.
public interface IMemberPersonalDataEraser
{
    Task EraseAsync(MemberErasure erasure, CancellationToken ct = default);
}
