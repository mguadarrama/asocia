namespace Asocia.Core.Fees;

// Cuantas deudas ha creado una generacion y cuantos socios ya la tenian.
public sealed record FeeChargeGenerationResult(int Created, int AlreadyExisted);

// Deudas y pagos manuales. Los pagos que llegan por el banco (tarea 032)
// reutilizan RecordPaymentAsync pasando el bankTransactionId.
// Todos los metodos validan sus argumentos y lanzan:
// - KeyNotFoundException si la deuda, el pago, el socio o el tipo no existen;
// - FeeOverpaymentException si el pago supera lo pendiente sin permiso;
// - FeeValidationException con su codigo si se incumple una regla de negocio
//   (socio de alta, tipo que no toca, concepto vacio, cuota ya anulada...);
// - ArgumentException si el importe no es positivo o tiene mas de 2 decimales
//   (regla de dinero compartida con la caja y el banco);
// - InvalidOperationException si se viola otra regla de estado (deuda anulada,
//   doble anulacion).
// RecordPaymentAsync puede ejecutarse dentro de una transaccion abierta
// por quien lo llama: no abre la suya si ya hay una activa.
public interface IFeeChargeService
{
    Task<FeeChargeGenerationResult> GenerateForPeriodAsync(
        int feeTypeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly dueDate,
        decimal amount,
        string concept,
        CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de generacion.
    Task<FeeChargeGenerationResult> GenerateAsync(
        FeeChargeGenerateCommand command, CancellationToken ct = default);

    Task<FeeCharge> CreateSingleAsync(
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        string concept,
        CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de cuota suelta.
    Task<FeeCharge> CreateAsync(
        FeeChargeCreateCommand command, CancellationToken ct = default);

    Task<FeePayment> RecordPaymentAsync(
        int chargeId,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        int? bankTransactionId = null,
        int? recordedByMemberId = null,
        string? notes = null,
        bool allowOverpayment = false,
        CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de pago a mano.
    Task<FeePayment> RecordPaymentAsync(
        FeePaymentCommand command, CancellationToken ct = default);

    Task RemovePaymentAsync(int paymentId, CancellationToken ct = default);

    Task CancelAsync(int chargeId, string reason, CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario de anulacion.
    Task CancelAsync(
        FeeChargeCancelCommand command, CancellationToken ct = default);
}
