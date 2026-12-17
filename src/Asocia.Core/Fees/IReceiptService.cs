namespace Asocia.Core.Fees;

// Resumen de un recibo para las listas de cuotas. Es el recibo emitido si
// lo hay; si no, el último anulado (para enseñar su estado).
public sealed record ReceiptInfo(
    int Id,
    string Number,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    bool IsManualCancellation);

// Un pago tal como quedó copiado en el recibo.
public sealed record ReceiptPaymentLine(DateOnly PaidOn, PaymentMethod Method, decimal Amount);

// Todos los datos copiados en un recibo, con el logo actual de la entidad
// (PNG/JPEG) para el PDF. El logo no se copia: se lee al descargar.
public sealed record ReceiptDetails(
    int Id,
    string Number,
    int FeeChargeId,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    // Fecha de emisión y de anulación en la zona horaria de la asociación:
    // es la que se imprime en el PDF y la del año del número.
    DateOnly IssuedOn,
    DateTime? CancelledAtUtc,
    DateOnly? CancelledOn,
    string? CancelReason,
    bool IsManualCancellation,
    string Culture,
    string EntityName,
    string? EntityTaxId,
    int MemberId,
    string MemberName,
    int? MemberNumber,
    string? MemberTaxId,
    string Concept,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal Amount,
    IReadOnlyList<ReceiptPaymentLine> Payments,
    byte[]? LogoImage);

public sealed record ReceiptCancelCommand(int ReceiptId, string Reason);

// Recibos de cuotas pagadas. La emisión es automática al pagar del todo
// una cuota (banco, caja o a mano: los tres caminos pasan por
// IFeeChargeService.RecordPaymentAsync) y la anulación va con la
// operación que quita el pago, en la misma transacción.
//
// - Una cuota pagada tiene como mucho un recibo emitido (idempotente).
// - Pago parcial: no hay recibo. Si al quitar un pago la cuota deja de
//   estar pagada del todo, el recibo se anula. Si sigue pagada con otros
//   pagos, el recibo se queda como está.
// - Anular un recibo a mano con la cuota pagada no lo reemite solo: el
//   recibo nuevo con otro número sale con EmitPendingAsync.
// - Las cuotas ya pagadas antes de existir recibos no se emiten solas:
//   las emite EmitPendingAsync («Emitir recibos pendientes»).
public interface IReceiptService
{
    // Tras registrar un pago que puede completar la cuota.
    Task SyncAfterPaymentRecordedAsync(int chargeId, CancellationToken ct = default);

    // Tras quitar un pago (a mano, al deshacer una conciliación o al
    // borrar un cobro de caja).
    Task SyncAfterPaymentRemovedAsync(int chargeId, CancellationToken ct = default);

    // «Emitir recibos pendientes»: emite un recibo por cada cuota pagada
    // del todo que no tenga uno emitido (también si el anterior se anuló
    // a mano) y anula los que queden de cuotas ya no pagadas. Devuelve
    // cuántos ha emitido. Es idempotente.
    Task<int> EmitPendingAsync(CancellationToken ct = default);

    // El recibo emitido de la cuota, o el último anulado. Null si la
    // cuota no tiene ningún recibo.
    Task<ReceiptInfo?> GetByChargeAsync(int chargeId, CancellationToken ct = default);

    Task<ReceiptInfo?> GetByIdAsync(int receiptId, CancellationToken ct = default);

    // Datos copiados del recibo para el PDF. Null si no existe.
    Task<ReceiptDetails?> GetDetailsAsync(int receiptId, CancellationToken ct = default);

    // Anulación manual con motivo. Lanza KeyNotFoundException si no
    // existe, InvalidOperationException si ya está anulado y
    // FeeValidationException si el motivo falta o sobra.
    Task CancelAsync(ReceiptCancelCommand command, CancellationToken ct = default);
}

// Un par etiqueta/valor ya formateado para el PDF (lo compone la capa Web
// con sus textos y su cultura; el generador solo maqueta).
public sealed record ReceiptDocumentRow(string Label, string Value);

// Una línea de pago ya formateada para el PDF.
public sealed record ReceiptDocumentPayment(string Date, string Method, string Amount);

// Lo que el generador del PDF necesita, ya traducido y formateado.
public sealed record ReceiptDocumentInput(
    string Title,
    string? CancelledBanner,
    string? CancelledDetail,
    IReadOnlyList<ReceiptDocumentRow> Rows,
    string PaymentsTitle,
    string ColumnDate,
    string ColumnMethod,
    string ColumnAmount,
    IReadOnlyList<ReceiptDocumentPayment> Payments,
    string TotalLabel,
    string TotalValue,
    string IssuedLabel,
    string IssuedValue,
    string Footer,
    byte[]? LogoImage);

public interface IReceiptPdfGenerator
{
    byte[] Generate(ReceiptDocumentInput input);
}
