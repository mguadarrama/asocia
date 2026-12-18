namespace Asocia.Core.Fees;

public enum ReceiptStatus
{
    Issued,
    Cancelled,
}

// Motivos de anulación que el código necesita reconocer después. Se guardan
// en Receipt.CancelReason; el texto no se enseña al usuario tal cual: la
// interfaz traduce el código. El motivo de una anulación hecha a mano por
// el tesorero sí es texto libre (lo escribe la persona).
public static class ReceiptCancelReasons
{
    // El pago (o un pago) se deshizo y la cuota dejó de estar pagada del
    // todo. No lo escribe una persona.
    public const string PaymentRemoved = "payment_removed";
}

// Recibo de una cuota pagada. Es un justificante de pago, no una factura:
// no lleva IVA ni entra en Verifactu.
//
// El número es correlativo por año de emisión (2026-0001…) y nunca se
// reutiliza: un recibo anulado conserva el suyo para siempre.
//
// Los campos EntityName…Culture son una copia de los datos en el momento
// de emitirlo, para que el recibo no cambie si luego cambian la ficha del
// socio o los ajustes de la entidad. Nunca se borra una fila: si un pago
// se deshace, el recibo se anula y, si se vuelve a pagar, se emite otro
// con número nuevo.
public sealed class Receipt
{
    public int Id { get; set; }

    // «2026-0001»: año de emisión y secuencia dentro del año.
    public string Number { get; set; } = "";

    public int Year { get; set; }

    public int Sequence { get; set; }

    public int FeeChargeId { get; set; }

    // Copia del socio titular en el momento de emitir.
    public int MemberId { get; set; }

    public ReceiptStatus Status { get; set; }

    public DateTime IssuedAtUtc { get; set; }

    public DateTime? CancelledAtUtc { get; set; }

    // Motivo libre si lo anuló el tesorero; ReceiptCancelReasons si la
    // anulación fue automática al deshacer un pago.
    public string? CancelReason { get; set; }

    // True si lo anuló a mano el tesorero (con motivo), frente a una
    // anulación automática al quitar un pago. Es un dato aparte de
    // CancelReason y de BlocksAutoReissue: no se pierde al limpiar la
    // marca de bloqueo ni cuando la anonimización borra el motivo libre.
    public bool IsManualCancellation { get; set; }

    // True solo cuando el tesorero anuló el recibo con la cuota aún
    // pagada: la sincronización automática no debe emitir otro mientras
    // la cuota siga pagada del todo. Se limpia en cuanto la cuota deja
    // de estar pagada (entonces, si se vuelve a pagar, sale recibo nuevo).
    // «Emitir recibos pendientes» emite otro igualmente.
    public bool BlocksAutoReissue { get; set; }

    // --- Copia de los datos al emitir -----------------------------------

    // Nombre y NIF (TaxId) de la entidad.
    public string EntityName { get; set; } = "";

    public string? EntityTaxId { get; set; }

    // Nombre, número y NIF del socio.
    public string MemberName { get; set; } = "";

    public int? MemberNumber { get; set; }

    public string? MemberNationalId { get; set; }

    public string Concept { get; set; } = "";

    public DateOnly? PeriodStart { get; set; }

    public DateOnly? PeriodEnd { get; set; }

    // Importe de la cuota.
    public decimal Amount { get; set; }

    // Último pago cubierto por el recibo (fecha y forma).
    public DateOnly PaidOn { get; set; }

    public PaymentMethod PaymentMethod { get; set; }

    // Una línea por pago cubierto: «yyyy-MM-dd|Método|importe» con el
    // importe en formato invariante. Lo lee el generador del PDF.
    public string PaymentsDetail { get; set; } = "";

    // Idioma del socio al emitir (ca o es): el del PDF.
    public string Culture { get; set; } = "es";

    public FeeCharge? FeeCharge { get; set; }

    public Members.Member? Member { get; set; }

    // Anulación a mano por el tesorero, con un motivo ya limpio
    // (FeeRules.CleanReceiptCancelReason). Un recibo anulado no se vuelve a
    // anular. Bloquea la reemisión automática mientras la cuota siga
    // pagada; «Emitir recibos pendientes» emite otro igualmente.
    public void CancelManually(string reason, DateTime cancelledAtUtc)
    {
        if (Status != ReceiptStatus.Issued)
        {
            throw new InvalidOperationException($"El recibo {Id} ya está anulado.");
        }

        Status = ReceiptStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelReason = reason;
        IsManualCancellation = true;
        BlocksAutoReissue = true;
    }
}
