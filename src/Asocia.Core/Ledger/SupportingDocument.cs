using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Estado del justificante: pendiente mientras no esta vinculado a ningun
// movimiento y vinculado cuando lo esta. No se guarda: se deduce del vinculo.
public enum SupportingDocumentStatus
{
    Pending,
    Linked,
}

// De donde llego el fichero. Email lo usa el buzon de la tarea 257; aqui lo
// sube una persona.
public enum SupportingDocumentSource
{
    Manual,
    Email,
}

// Tipo de movimiento al que se puede vincular un justificante.
public enum SupportingDocumentTargetKind
{
    BankTransaction,
    CashEntry,
}

// Fichero (factura o ticket) que justifica un movimiento del banco o de la
// caja. Vive en <DataPath>/uploads/documents con un nombre aleatorio; el
// nombre original solo se guarda en la base de datos. Un justificante puede
// estar pendiente (sin movimiento) o vinculado a uno del banco o de la caja,
// nunca a los dos.
public sealed class SupportingDocument
{
    public int Id { get; set; }

    public string OriginalFileName { get; set; } = "";

    // Tipo detectado por la firma del fichero, no por la extension.
    public string ContentType { get; set; } = "";

    public long SizeBytes { get; set; }

    // Nombre aleatorio dentro de <DataPath>/uploads/documents.
    public string StoredFileName { get; set; } = "";

    public DateTime UploadedAtUtc { get; set; }

    public int? UploadedByMemberId { get; set; }

    public SupportingDocumentSource Source { get; set; } = SupportingDocumentSource.Manual;

    // Direccion del remitente cuando el justificante llego por email. En los
    // subidos a mano es null. El nombre del socio (si el remitente es uno)
    // va en UploadedByMemberId.
    public string? SenderEmail { get; set; }

    public string? Notes { get; set; }

    // Importe y fecha que escribe quien lo sube. Son opcionales y sirven para
    // proponer el movimiento: no son los del movimiento real.
    public decimal? Amount { get; set; }

    public DateOnly? Date { get; set; }

    public int? BankTransactionId { get; set; }

    public int? CashEntryId { get; set; }

    public BankTransaction? BankTransaction { get; set; }

    public CashEntry? CashEntry { get; set; }

    public SupportingDocumentStatus Status =>
        BankTransactionId is not null || CashEntryId is not null
            ? SupportingDocumentStatus.Linked
            : SupportingDocumentStatus.Pending;
}
