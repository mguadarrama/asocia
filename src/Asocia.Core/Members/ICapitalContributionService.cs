namespace Asocia.Core.Members;

// Un movimiento de capital social ya leido, con el nombre de quien lo
// apunto (la ficha lo muestra; nunca el id suelto).
public sealed record CapitalEntry(
    int Id,
    DateOnly EntryDate,
    decimal Amount,
    string? Concept,
    int? RecordedByMemberId,
    string? RecordedByName,
    DateTime CreatedAtUtc);

// El capital de un socio: sus movimientos y el saldo (suma de los importes).
public sealed record MemberCapital(
    int MemberId,
    decimal Balance,
    IReadOnlyList<CapitalEntry> Entries);

// Una fila del listado general: el total de capital de cada socio.
public sealed record CapitalMemberBalance(
    int MemberId,
    int? MemberNumber,
    string FullName,
    decimal Balance);

// Listado general del modulo: los socios con movimientos y el total de la
// entidad.
public sealed record CapitalOverview(
    IReadOnlyList<CapitalMemberBalance> Items,
    decimal Total);

// Alta y correccion de un movimiento. El importe es positivo para una
// aportacion y negativo para una devolucion.
public sealed record CapitalEntryCommand(
    int MemberId,
    DateOnly EntryDate,
    decimal Amount,
    string? Concept,
    int? RecordedByMemberId);

// Lecturas y escrituras del capital social (solo cooperativas). Toda
// escritura deja una entrada en el historial del socio y mantiene el saldo.
public interface ICapitalContributionService
{
    // Si la instalacion es una cooperativa. Las lecturas de "Mis datos"
    // preguntan esto antes de pedir el capital.
    Task<bool> IsEnabledAsync(CancellationToken ct = default);

    // Movimientos y saldo de un socio real. Null si no existe (o es una
    // cuenta tecnica). Lanza Disabled si la entidad no es cooperativa.
    Task<MemberCapital?> GetMemberCapitalAsync(int memberId, CancellationToken ct = default);

    // Total por socio (solo los que tienen movimientos) y total de la
    // entidad. Lanza Disabled si la entidad no es cooperativa.
    Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default);

    // Alta: apunta un movimiento y deja la entrada CapitalAdded. Devuelve el
    // movimiento guardado. Lanza NegativeBalance si el saldo quedaria por
    // debajo de cero.
    Task<CapitalEntry> AddAsync(CapitalEntryCommand command, CancellationToken ct = default);

    // Correccion: cambia fecha, importe y concepto de un movimiento del
    // socio y deja la entrada CapitalUpdated. Lanza NegativeBalance si el
    // saldo quedaria por debajo de cero.
    Task<CapitalEntry> UpdateAsync(
        int memberId, int contributionId, CapitalEntryCommand command, CancellationToken ct = default);

    // Borrado del movimiento, con su entrada CapitalRemoved. Lanza
    // NegativeBalance si quitar el movimiento dejaria el saldo negativo.
    Task DeleteAsync(
        int memberId, int contributionId, int? recordedByMemberId, CancellationToken ct = default);
}
