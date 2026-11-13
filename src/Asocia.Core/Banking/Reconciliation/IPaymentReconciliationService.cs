namespace Asocia.Core.Banking.Reconciliation;

// Cuántos ingresos ha confirmado la operación masiva y cuántos ha saltado
// (sin sugerencia que llegue al mínimo o con un error de validación: quedan
// sin revisar para que el tesorero los mire a mano).
public sealed record ReconciliationBulkResult(int Confirmed, int Skipped);

// Confirma las sugerencias del emparejador y mantiene la revisión de cada
// movimiento. Cada operación es atómica: abre UNA transacción que envuelve
// todos los RecordPaymentAsync/RemovePaymentAsync y el cambio de estado del
// movimiento (o se aplica todo o nada). Si quien llama ya abrió una, la
// reutiliza como hace IFeeChargeService.
//
// Los errores de validación son ReconciliationException (con un código que
// la página traduce) o FeeOverpaymentException (si sobra dinero y no se
// aceptó el pago de más). KeyNotFoundException solo sale de IFeeChargeService
// en carreras que la validación previa no vio.
public interface IPaymentReconciliationService
{
    // Reparte el importe del movimiento entre las deudas en el orden dado
    // (como mucho lo pendiente de cada una), con RecordPaymentAsync, método
    // BankTransfer, paidOn = fecha contable y recordedBy = quien confirma.
    // Si sobra dinero: con allowOverpayment se suma al pago de la última
    // deuda; sin él, da FeeOverpaymentException. Marca el movimiento como
    // Matched con revisor y fecha (TimeProvider). Con learnAlias guarda el
    // texto del ordenante como MemberPayerAlias.
    Task ConfirmAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool learnAlias,
        int confirmedByMemberId,
        bool allowOverpayment = false,
        CancellationToken ct = default);

    // Confirma de golpe los ingresos sin revisar de la cuenta cuya mejor
    // sugerencia alcanza minScore, en una sola transacción. Cada movimiento
    // con error de validación se salta (queda Unreviewed): nunca acepta
    // pagos de más. Devuelve confirmados y saltados.
    Task<ReconciliationBulkResult> ConfirmAllAsync(
        int bankAccountId,
        double minScore,
        int confirmedByMemberId,
        CancellationToken ct = default);

    // El movimiento no es una cuota (lo clasificará la fase 2).
    Task MarkNotAFeeAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default);

    // El movimiento se ignora.
    Task IgnoreAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default);

    // Quita los pagos que generó ese movimiento y lo devuelve a Unreviewed
    // (limpia revisor y fecha). No borra los alias aprendidos. Para
    // NotAFee/Ignored también lo devuelve a Unreviewed.
    Task UndoAsync(int transactionId, CancellationToken ct = default);
}
