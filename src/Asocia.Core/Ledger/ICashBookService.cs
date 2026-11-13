namespace Asocia.Core.Ledger;

// Caja de efectivo: apuntes manuales y cobros de cuota en efectivo.
// Los apuntes de caja no vienen del banco, asi que se pueden editar y
// borrar; los que son un cobro de cuota (FeePaymentId) no cambian de
// importe ni de fecha: se borran enteros (apunte y pago) en una sola
// transaccion y el mes vuelve a estar pendiente.
public interface ICashBookService
{
    // Anade un apunte. El importe es positivo (entrada) o negativo (salida)
    // y nunca 0. Lanza ArgumentException si los datos no valen,
    // KeyNotFoundException si la caja o la categoria no existen e
    // InvalidOperationException si la caja esta desactivada.
    Task<CashEntry> AddEntryAsync(
        int cashAccountId,
        DateOnly date,
        string description,
        decimal amount,
        int? categoryId,
        int? createdByMemberId,
        CancellationToken ct = default);

    // Edita un apunte. Mismas validaciones que AddEntryAsync. En un cobro de
    // cuota no se puede cambiar ni el importe ni la fecha
    // (InvalidOperationException); la descripcion y la categoria si.
    Task<CashEntry> UpdateEntryAsync(
        int entryId,
        DateOnly date,
        string description,
        decimal amount,
        int? categoryId,
        int? updatedByMemberId,
        CancellationToken ct = default);

    // Borra un apunte. Si es un cobro de cuota, borra tambien su pago en la
    // misma transaccion.
    Task DeleteEntryAsync(int entryId, CancellationToken ct = default);

    // Cobra una cuota en efectivo. Usa el mes elegido con el mismo
    // planificador que el banco (IRecurringFeeService) y reparte el importe
    // entre los meses pendientes si da para varios. Devuelve los apuntes de
    // caja creados (uno por pago, cada uno enlazado a su FeePayment).
    Task<IReadOnlyList<CashEntry>> RecordFeeCashPaymentAsync(
        int memberId,
        DateOnly month,
        decimal amount,
        DateOnly date,
        int cashAccountId,
        int reviewerId,
        CancellationToken ct = default);

    // Saldo inicial mas la suma de los apuntes con Date <= date.
    Task<decimal> GetBalanceAsync(int cashAccountId, DateOnly date, CancellationToken ct = default);

    // Saldo de todas las cajas activas a la fecha indicada (tarjeta de Inicio).
    Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default);

    // Apuntes de una caja ordenados de mas antiguo a mas nuevo (fecha y
    // despues Id), para calcular el saldo acumulado de cada fila.
    Task<IReadOnlyList<CashEntry>> GetEntriesAsync(int cashAccountId, CancellationToken ct = default);
}
