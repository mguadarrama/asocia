namespace Asocia.Core.Ledger;

// Datos de la subida de un justificante. El tipo no se fia de lo que mande el
// navegador: se detecta por la firma del fichero. SizeBytes es el tamano real
// del contenido. Si llegan BankTransactionId y CashEntryId a la vez se
// rechaza: un justificante va a uno u otro, nunca a los dos.
public sealed record SupportingDocumentUpload(
    string OriginalFileName,
    Stream Content,
    long SizeBytes,
    decimal? Amount = null,
    DateOnly? Date = null,
    string? Notes = null,
    int? UploadedByMemberId = null,
    SupportingDocumentSource Source = SupportingDocumentSource.Manual,
    int? BankTransactionId = null,
    int? CashEntryId = null,
    string? SenderEmail = null);

// Un justificante ya guardado, sin entidad de EF. TargetLabel es un texto
// neutro para la pantalla (concepto del movimiento y cuenta); la fecha y el
// importe del movimiento van aparte.
public sealed record SupportingDocumentItem(
    int Id,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    DateTime UploadedAtUtc,
    string? UploadedBy,
    SupportingDocumentSource Source,
    string? SenderEmail,
    string? Notes,
    decimal? Amount,
    DateOnly? Date,
    SupportingDocumentStatus Status,
    SupportingDocumentTargetKind? TargetKind,
    int? TargetId,
    DateOnly? TargetDate,
    decimal? TargetAmount,
    string? TargetLabel);

// Movimiento que podria corresponder a un justificante pendiente. Los que ya
// tienen otro justificante van despues de los que no tienen ninguno.
public sealed record SupportingDocumentProposal(
    SupportingDocumentTargetKind Kind,
    int Id,
    DateOnly Date,
    decimal Amount,
    string Concept,
    string AccountName,
    bool HasSupportingDocuments);

// Gestion de los justificantes de un movimiento del banco o de un apunte de
// caja: subir, vincular, desvincular, borrar y proponer el movimiento que
// corresponde a un pendiente.
public interface ISupportingDocumentService
{
    Task<SupportingDocumentItem> UploadAsync(
        SupportingDocumentUpload upload, CancellationToken ct = default);

    Task<SupportingDocumentItem> LinkToBankTransactionAsync(
        int id, int bankTransactionId, CancellationToken ct = default);

    Task<SupportingDocumentItem> LinkToCashEntryAsync(
        int id, int cashEntryId, CancellationToken ct = default);

    Task<SupportingDocumentItem> UnlinkAsync(int id, CancellationToken ct = default);

    // Borra el registro y su fichero. Si el fichero ya no esta, no falla.
    Task DeleteAsync(int id, CancellationToken ct = default);

    Task<SupportingDocumentItem?> GetAsync(int id, CancellationToken ct = default);

    // El fichero para descargar, con su ficha.
    Task<SupportingDocumentFileContent?> OpenAsync(
        int id, CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListPendingAsync(
        CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListForBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListForCashEntryAsync(
        int cashEntryId, CancellationToken ct = default);

    // Movimientos del banco y de la caja con el mismo importe (con signo de
    // gasto o ingreso) y la fecha a +-10 dias. Los que no tienen justificante
    // salen primero. Vacio si el justificante no tiene importe o fecha.
    Task<IReadOnlyList<SupportingDocumentProposal>> ProposeAsync(
        int id, CancellationToken ct = default);
}

// Contenido del fichero y su ficha, para la descarga.
public sealed record SupportingDocumentFileContent(
    Stream Content, SupportingDocumentItem Document);
