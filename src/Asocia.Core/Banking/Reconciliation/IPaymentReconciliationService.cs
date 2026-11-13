namespace Asocia.Core.Banking.Reconciliation;

// Confirma las sugerencias del emparejador y mantiene la revisión de cada
// movimiento. Cada operación es atómica: abre UNA transacción que envuelve
// todos los RecordPaymentAsync/RemovePaymentAsync y el cambio de estado del
// movimiento (o se aplica todo o nada). Si quien llama ya abrió una, la
// reutiliza como hace IFeeChargeService.
//
// Errores (como en IFeeChargeService):
// - KeyNotFoundException si el movimiento, el socio o alguna deuda no existe;
// - FeeOverpaymentException si sobra dinero tras repartir entre las deudas;
// - InvalidOperationException si el movimiento no está Unreviewed, si no es
//   un ingreso, o si alguna deuda está anulada, no es del socio o no tiene
//   pendiente.
public interface IPaymentReconciliationService
{
    // Reparte el importe del movimiento entre las deudas en el orden dado
    // (como mucho lo pendiente de cada una), con RecordPaymentAsync, método
    // BankTransfer, paidOn = fecha contable y recordedBy = quien confirma.
    // Marca el movimiento como Matched con revisor y fecha (TimeProvider).
    // Con learnAlias guarda el texto del ordenante como MemberPayerAlias.
    Task ConfirmAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool learnAlias,
        int confirmedByMemberId,
        CancellationToken ct = default);

    // Confirma de golpe los ingresos sin revisar de la cuenta cuya mejor
    // sugerencia alcanza minScore. Una sola transacción: o todos o ninguno.
    // Devuelve cuántos ha confirmado.
    Task<int> ConfirmAllAsync(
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
