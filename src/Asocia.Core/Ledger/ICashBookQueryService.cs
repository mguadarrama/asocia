namespace Asocia.Core.Ledger;

// Filtro de la pagina de caja. Las fechas llegan ya validadas por la pagina
// (el formato es cosa suya); Month manda sobre From/To, como antes.
public sealed record CashBookQuery(
    int? CashAccountId = null,
    DateOnly? Month = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int? CategoryId = null);

// Caja para el desplegable del filtro (todas, activas e inactivas).
public sealed record CashAccountOption(
    int Id, string Name, bool IsActive, decimal OpeningBalance);

// Un apunte de caja en pantalla, sin entidad de EF.
public sealed record CashEntryItem(
    int Id,
    int CashAccountId,
    DateOnly Date,
    string Description,
    decimal Amount,
    int? CategoryId,
    bool IsFeePayment)
{
    public static CashEntryItem From(CashEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new CashEntryItem(
            entry.Id,
            entry.CashAccountId,
            entry.Date,
            entry.Description,
            entry.Amount,
            entry.CategoryId,
            entry.FeePaymentId.HasValue);
    }
}

// Una fila del listado con su saldo acumulado, su categoria y, si es un
// cobro de cuota, el nombre del socio (que sale del pago enlazado).
public sealed record CashEntryRow(
    CashEntryItem Entry,
    decimal BalanceAfter,
    LedgerCategoryItem? Category,
    string? MemberName,
    int SupportingDocumentCount);

// Todo lo que necesita la pagina de caja: cuentas, filtros efectivos,
// categorias, meses del desplegable, filas y totales del filtro.
public sealed record CashBookPage(
    DateOnly Today,
    IReadOnlyList<CashAccountOption> Accounts,
    int? AccountId,
    IReadOnlyList<LedgerCategoryItem> Categories,
    IReadOnlyList<DateOnly> Months,
    IReadOnlyList<CashEntryRow> Rows,
    decimal CurrentBalance,
    decimal TotalIncomes,
    decimal TotalExpenses);

// Apunte para el formulario de edicion, con las categorias activas.
public sealed record CashEntryEdit(
    CashEntryItem Entry,
    IReadOnlyList<LedgerCategoryItem> Categories);

// Un mes de cuota en el buscador de socios de la caja.
public sealed record CashFeeMonth(
    DateOnly PeriodStart,
    decimal Amount,
    decimal Pending,
    bool Paid,
    bool Suggested);

// Un socio con sus meses de cuota, listo para el formulario de cobro.
public sealed record CashFeeMember(
    int MemberId,
    string Name,
    string? Alias,
    int? Number,
    bool HasMonthlyFee,
    IReadOnlyList<CashFeeMonth> Months);

// Lecturas de la pagina de caja. La API usara las mismas consultas.
public interface ICashBookQueryService
{
    // Cuentas, filtros aplicados, saldo actual, meses con apuntes, filas con
    // saldo acumulado y totales. Si no se indica caja, usa la primera activa
    // (o la primera que haya). Sin cajas devuelve la pagina vacia.
    Task<CashBookPage> GetPageAsync(CashBookQuery query, CancellationToken ct = default);

    // Apunte para editar, con las categorias activas. Null si no existe.
    Task<CashEntryEdit?> GetEntryAsync(int entryId, CancellationToken ct = default);

    // Socios reales activos que coinciden con el texto (numero, nombre o
    // alias), con sus meses de cuota. Vacio si el texto esta en blanco.
    Task<IReadOnlyList<CashFeeMember>> SearchFeeMembersAsync(
        string? query, DateOnly today, CancellationToken ct = default);

    // Saldo inicial mas la suma de los apuntes con Date <= date. Lanza
    // KeyNotFoundException si la caja no existe.
    Task<decimal> GetBalanceAsync(int cashAccountId, DateOnly date, CancellationToken ct = default);

    // Saldo de todas las cajas activas a la fecha indicada.
    Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default);

    // Apuntes de una caja, sin seguimiento, de mas antiguo a mas nuevo
    // (fecha y despues Id).
    Task<IReadOnlyList<CashEntry>> GetEntriesAsync(int cashAccountId, CancellationToken ct = default);
}
