using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Movimiento del banco en pantalla, sin entidad de EF ni seguimiento.
public sealed record BankMovementItem(
    int Id,
    DateOnly BookingDate,
    string Movement,
    string Details,
    decimal Amount,
    int? CategoryId)
{
    public static BankMovementItem From(BankTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return new BankMovementItem(
            transaction.Id,
            transaction.BookingDate,
            transaction.Movement,
            transaction.Details,
            transaction.Amount,
            transaction.CategoryId);
    }
}

// Cuenta del banco para el desplegable del filtro.
public sealed record BankAccountOption(int Id, string DisplayName);

// Filtro de la cola de clasificacion: cuenta, tipo (all/expense/income) y
// pagina. El servicio normaliza el tipo y acota la pagina.
public sealed record ClassificationQueueQuery(
    int? AccountId = null,
    string? Kind = null,
    int? PageNumber = null);

// Una tarjeta de clasificar: el movimiento, la sugerencia de las reglas y
// las categorias que valen segun su signo.
public sealed record ClassificationCard(
    BankMovementItem Transaction,
    LedgerCategoryItem? Suggested,
    IReadOnlyList<LedgerCategoryItem> Categories)
{
    public bool DetailsEmpty => string.IsNullOrWhiteSpace(Transaction.Details);
}

// Todo lo que necesita la pagina de clasificar.
public sealed record ClassificationQueue(
    IReadOnlyList<BankAccountOption> Accounts,
    int? AccountId,
    string Kind,
    int PageNumber,
    int PageCount,
    int TotalPending,
    int SuggestedCount,
    IReadOnlyList<ClassificationCard> Cards);

// Una fila de Movimientos ya clasificados: el movimiento, su categoria y
// las categorias que puede elegir segun el signo.
public sealed record ClassifiedMovementRow(
    BankMovementItem Transaction,
    LedgerCategoryItem? Category,
    IReadOnlyList<LedgerCategoryItem> Options);

// Totales de Movimientos por categoria (el signo natural: gastos en
// positivo, ingresos en positivo).
public sealed record MovementCategoryTotal(
    string CategoryName,
    decimal Expenses,
    decimal Incomes)
{
    public decimal Balance => Incomes - Expenses;
}

// Lectura de la pagina Movimientos: anos con movimientos clasificados, el
// ano y el filtro aplicados, las filas y los totales del ano completo.
public sealed record ClassifiedMovements(
    IReadOnlyList<int> Years,
    int Year,
    int? CategoryId,
    IReadOnlyList<LedgerCategoryItem> Categories,
    IReadOnlyList<ClassifiedMovementRow> Rows,
    IReadOnlyList<MovementCategoryTotal> Totals,
    decimal TotalExpenses,
    decimal TotalIncomes);

// Lecturas de la cola de clasificar (Ledger/Classify) y de los movimientos
// ya clasificados (Ledger/Movements). La API usara las mismas consultas.
public interface ILedgerMovementQueryService
{
    // Cuentas, pendientes paginados de 25 en 25 por fecha e Id, y cuantos
    // pendientes tienen sugerencia en toda la instalacion.
    Task<ClassificationQueue> GetClassificationQueueAsync(
        ClassificationQueueQuery query, CancellationToken ct = default);

    // Movimientos clasificados del ano (o del ano actual), con filtro
    // opcional por categoria. Los totales son siempre del ano completo.
    Task<ClassifiedMovements> GetClassifiedAsync(
        int? year, int? categoryId, CancellationToken ct = default);
}
