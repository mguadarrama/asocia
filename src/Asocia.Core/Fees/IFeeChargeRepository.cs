namespace Asocia.Core.Fees;

// Puerto de salida del agregado FeeCharge: la deuda con sus pagos. Lo
// implementa EfFeeChargeRepository sobre el AsociaDbContext del scope, así
// que lo que carga y marca se guarda con IUnitOfWork junto con lo de los
// demás repositorios (y dentro de la transacción abierta, si la hay).
//
// Todas las deudas se devuelven con seguimiento y con Payments cargado:
// los métodos de FeeCharge (Cancel, RecordPayment, RemovePayment) lo
// necesitan.
public interface IFeeChargeRepository
{
    Task<FeeCharge?> FindAsync(int chargeId, CancellationToken ct = default);

    // La deuda con el socio titular cargado (para copiar sus datos en el
    // recibo).
    Task<FeeCharge?> FindWithMemberAsync(int chargeId, CancellationToken ct = default);

    // Las deudas con esos ids que existan, en una sola consulta (la
    // conciliación reparte un ingreso entre varias). Sin orden garantizado.
    Task<IReadOnlyList<FeeCharge>> ListByIdsAsync(
        IReadOnlyCollection<int> chargeIds, CancellationToken ct = default);

    // Las deudas con algún pago de ese movimiento del banco, por id.
    Task<IReadOnlyList<FeeCharge>> ListByBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default);

    // La deuda a la que pertenece el pago, o null si el pago no existe.
    Task<FeeCharge?> FindByPaymentAsync(int paymentId, CancellationToken ct = default);

    // Todas las deudas con su socio titular («Emitir recibos pendientes»).
    Task<IReadOnlyList<FeeCharge>> ListWithMemberAsync(CancellationToken ct = default);

    // Cierto si el pago tiene un apunte de caja enlazado.
    Task<bool> IsPaymentLinkedToCashEntryAsync(int paymentId, CancellationToken ct = default);

    // Socios que ya tienen una deuda de ese tipo y periodo.
    Task<IReadOnlySet<int>> ListMemberIdsWithChargeAsync(
        int feeTypeId, DateOnly periodStart, CancellationToken ct = default);

    // Cierto si el tipo ya tiene alguna deuda.
    Task<bool> AnyForFeeTypeAsync(int feeTypeId, CancellationToken ct = default);

    // Cuotas mensuales automáticas (IsRecurring) del socio, de cualquier
    // tipo y estado.
    Task<IReadOnlyList<FeeCharge>> ListRecurringAsync(int memberId, CancellationToken ct = default);

    // Las mismas, solo con PeriodStart entre from y to (ambos incluidos).
    Task<IReadOnlyList<FeeCharge>> ListRecurringBetweenAsync(
        int memberId, DateOnly from, DateOnly to, CancellationToken ct = default);

    // Las no anuladas.
    Task<IReadOnlyList<FeeCharge>> ListActiveRecurringAsync(int memberId, CancellationToken ct = default);

    // La cuota mensual automática del socio para ese mes (día 1), de
    // cualquier tipo y estado, o null.
    Task<FeeCharge?> FindRecurringMonthAsync(int memberId, DateOnly month, CancellationToken ct = default);

    void Add(FeeCharge charge);

    // Marca el pago para borrarlo con el siguiente guardado (después de
    // FeeCharge.RemovePayment, que comprueba las reglas).
    void RemovePayment(FeePayment payment);

    // Olvida las deudas añadidas y aún sin guardar, tras un
    // UniqueConstraintException: otra llamada creó las mismas a la vez.
    void DiscardPendingAdds();
}
