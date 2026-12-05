using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Documents;

// Un justificante tal como lo ve el cliente. El nombre del fichero en disco
// no sale de la API: solo el original. El estado se deduce del vinculo.
public sealed record SupportingDocumentResponse(
    int Id,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    DateTime UploadedAtUtc,
    string? UploadedBy,
    string Source,
    string? SenderEmail,
    string? Notes,
    decimal? Amount,
    DateOnly? Date,
    string Status,
    int? BankTransactionId,
    int? CashEntryId,
    DateOnly? TargetDate,
    decimal? TargetAmount,
    string? TargetLabel);

public sealed record SupportingDocumentListResponse(
    IReadOnlyList<SupportingDocumentResponse> Items);

// Propuesta de movimiento para un justificante pendiente.
public sealed record SupportingDocumentProposalResponse(
    string Kind,
    int Id,
    DateOnly Date,
    decimal Amount,
    string Concept,
    string AccountName,
    bool HasSupportingDocuments);

public sealed record SupportingDocumentProposalListResponse(
    IReadOnlyList<SupportingDocumentProposalResponse> Items);

// Vincular y desvincular. El cuerpo solo lleva el movimiento elegido.
public sealed record LinkBankTransactionRequest(int? BankTransactionId);

public sealed record LinkCashEntryRequest(int? CashEntryId);

// Cuerpo del formulario de subida (multipart/form-data). Se lee a mano para
// poder cortar la peticion antes de construir el formulario.
public sealed record SupportingDocumentUploadForm(
    IFormFile? File,
    decimal? Amount,
    DateOnly? Date,
    string? Notes,
    int? BankTransactionId,
    int? CashEntryId);

public static class SupportingDocumentMapping
{
    public static SupportingDocumentResponse ToResponse(this SupportingDocumentItem item) =>
        new(
            item.Id,
            item.OriginalFileName,
            item.ContentType,
            item.SizeBytes,
            item.UploadedAtUtc,
            item.UploadedBy,
            item.Source.ToString(),
            item.SenderEmail,
            item.Notes,
            item.Amount,
            item.Date,
            item.Status.ToString(),
            item.TargetKind == SupportingDocumentTargetKind.BankTransaction
                ? item.TargetId
                : null,
            item.TargetKind == SupportingDocumentTargetKind.CashEntry
                ? item.TargetId
                : null,
            item.TargetDate,
            item.TargetAmount,
            item.TargetLabel);

    public static SupportingDocumentProposalResponse ToResponse(
        this SupportingDocumentProposal proposal) =>
        new(
            proposal.Kind.ToString(),
            proposal.Id,
            proposal.Date,
            proposal.Amount,
            proposal.Concept,
            proposal.AccountName,
            proposal.HasSupportingDocuments);
}
