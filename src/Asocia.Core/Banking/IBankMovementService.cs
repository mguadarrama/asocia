namespace Asocia.Core.Banking;

// Filtro del listado de movimientos del banco. Las fechas llegan ya leídas
// (la página conserva el texto escrito para poder corregirlo) y el servicio
// normaliza el tipo y el estado: «income» y «expense» o cualquier otra cosa
// (todo), y el nombre de un BankTransactionStatus o nada.
public sealed record BankMovementQuery(
    int? AccountId = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? Kind = null,
    string? Status = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 100);

// Un movimiento tal como se enseña en la lista: sin entidad de EF ni
// seguimiento. La cobertura («marzo y abril 2027») la compone la página con
// los conceptos y la cultura vigente.
public sealed record BankMovementListItem(
    int Id,
    DateOnly BookingDate,
    DateOnly ValueDate,
    string Movement,
    string Details,
    decimal Amount,
    decimal? Balance,
    BankTransactionStatus Status,
    int? MemberId,
    string? MemberAlias,
    string? MemberName,
    IReadOnlyList<string> Concepts,
    int? CategoryId,
    string? CategoryName,
    int SupportingDocumentCount);

// Página del listado: cuentas para el desplegable, filtros ya normalizados,
// las filas de la página y los totales de todo lo filtrado (no solo de la
// página). Los gastos van en positivo.
public sealed record BankMovementPage(
    IReadOnlyList<BankAccountSummary> Accounts,
    int? AccountId,
    string Kind,
    BankTransactionStatus? Status,
    string? Search,
    IReadOnlyList<BankMovementListItem> Rows,
    int PageNumber,
    int PageCount,
    int TotalCount,
    decimal TotalIncomes,
    decimal TotalExpenses)
{
    public decimal TotalBalance => TotalIncomes - TotalExpenses;
}

// Listado de movimientos de una cuenta con sus filtros, orden, totales y
// paginación. La API usará la misma consulta.
public interface IBankMovementService
{
    Task<BankMovementPage> ListAsync(BankMovementQuery query, CancellationToken ct = default);
}
