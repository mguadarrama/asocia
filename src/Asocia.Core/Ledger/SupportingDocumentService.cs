using Asocia.Core.Common;

namespace Asocia.Core.Ledger;

// Caso de uso de los justificantes de gastos e ingresos: ficheros con nombre
// aleatorio (IDocumentStorage) unidos a un movimiento del banco o a un
// apunte de caja (uno u otro, nunca los dos). Las lecturas, la descarga y
// las propuestas se reenvían a ISupportingDocumentQueryService.
public sealed class SupportingDocumentService(
    ISupportingDocumentRepository documents,
    ILedgerBankTransactionRepository bankTransactions,
    ICashMovementRepository cashEntries,
    ISupportingDocumentQueryService queries,
    IDocumentStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    SupportingDocumentOptions options) : ISupportingDocumentService
{
    private long MaxBytes => Math.Max(1, options.MaxBytes);

    public async Task<SupportingDocumentItem> UploadAsync(
        SupportingDocumentUpload upload, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(upload);

        if (upload.BankTransactionId is not null && upload.CashEntryId is not null)
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TargetConflict,
                "A supporting document cannot be linked to a bank transaction and a cash entry at the same time.");
        }

        if (upload.BankTransactionId is { } bankId && !await bankTransactions.ExistsAsync(bankId, ct))
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TargetNotFound,
                $"The bank transaction {bankId} does not exist.");
        }

        if (upload.CashEntryId is { } cashId && !await cashEntries.ExistsAsync(cashId, ct))
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TargetNotFound,
                $"The cash entry {cashId} does not exist.");
        }

        if (upload.SizeBytes <= 0)
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.EmptyFile, "The file is empty.");
        }

        if (upload.SizeBytes > MaxBytes)
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TooLarge,
                $"The file is larger than {MaxBytes} bytes.");
        }

        byte[] bytes;
        using (var buffer = new MemoryStream())
        {
            await upload.Content.CopyToAsync(buffer, ct);
            bytes = buffer.ToArray();
        }

        if (bytes.Length == 0)
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.EmptyFile, "The file is empty.");
        }

        if (bytes.Length > MaxBytes)
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TooLarge,
                $"The file is larger than {MaxBytes} bytes.");
        }

        var contentType = SupportingDocumentFile.DetectContentType(
            bytes.AsSpan(0, Math.Min(bytes.Length, SupportingDocumentFile.HeaderBytes)))
            ?? throw new SupportingDocumentException(
                SupportingDocumentErrorCode.UnsupportedType,
                "The file is not a PDF, JPEG, PNG, HEIC or WebP.");

        var storedFileName = Guid.NewGuid().ToString("N")
            + SupportingDocumentFile.ExtensionFor(contentType);
        await storage.SaveAsync(storedFileName, bytes, ct);

        var document = new SupportingDocument
        {
            OriginalFileName = LedgerRules.SafeOriginalFileName(upload.OriginalFileName),
            ContentType = contentType,
            SizeBytes = bytes.Length,
            StoredFileName = storedFileName,
            UploadedAtUtc = time.GetUtcNow().UtcDateTime,
            UploadedByMemberId = upload.UploadedByMemberId,
            Source = upload.Source,
            SenderEmail = LedgerRules.CleanSenderEmail(upload.SenderEmail),
            Notes = LedgerRules.CleanDocumentNotes(upload.Notes),
            Amount = upload.Amount,
            Date = upload.Date,
            BankTransactionId = upload.BankTransactionId,
            CashEntryId = upload.CashEntryId,
        };

        try
        {
            documents.Add(document);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            // Si la base de datos falla, el fichero no se queda huerfano.
            storage.DeleteQuietly(storedFileName);
            throw;
        }

        return (await queries.GetAsync(document.Id, ct))!;
    }

    public Task<SupportingDocumentItem> LinkToBankTransactionAsync(
        int id, int bankTransactionId, CancellationToken ct = default) =>
        LinkAsync(id, SupportingDocumentTargetKind.BankTransaction, bankTransactionId, ct);

    public Task<SupportingDocumentItem> LinkToCashEntryAsync(
        int id, int cashEntryId, CancellationToken ct = default) =>
        LinkAsync(id, SupportingDocumentTargetKind.CashEntry, cashEntryId, ct);

    public async Task<SupportingDocumentItem> UnlinkAsync(
        int id, CancellationToken ct = default)
    {
        var document = await documents.FindAsync(id, ct) ?? throw NotFound(id);

        document.BankTransactionId = null;
        document.CashEntryId = null;
        await unitOfWork.SaveChangesAsync(ct);
        return (await queries.GetAsync(id, ct))!;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var document = await documents.FindAsync(id, ct) ?? throw NotFound(id);

        var storedFileName = document.StoredFileName;
        documents.Remove(document);
        await unitOfWork.SaveChangesAsync(ct);

        // Primero la base de datos: si el borrado falla, el fichero sigue
        // localizable. Si ya no esta, no es un error.
        storage.DeleteQuietly(storedFileName);
    }

    public Task<SupportingDocumentItem?> GetAsync(int id, CancellationToken ct = default) =>
        queries.GetAsync(id, ct);

    public Task<SupportingDocumentFileContent?> OpenAsync(int id, CancellationToken ct = default) =>
        queries.OpenAsync(id, ct);

    public Task<IReadOnlyList<SupportingDocumentItem>> ListPendingAsync(CancellationToken ct = default) =>
        queries.ListPendingAsync(ct);

    public Task<IReadOnlyList<SupportingDocumentItem>> ListForBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default) =>
        queries.ListForBankTransactionAsync(bankTransactionId, ct);

    public Task<IReadOnlyList<SupportingDocumentItem>> ListForCashEntryAsync(
        int cashEntryId, CancellationToken ct = default) =>
        queries.ListForCashEntryAsync(cashEntryId, ct);

    public Task<IReadOnlyList<SupportingDocumentProposal>> ProposeAsync(
        int id, CancellationToken ct = default) =>
        queries.ProposeAsync(id, ct);

    private async Task<SupportingDocumentItem> LinkAsync(
        int id,
        SupportingDocumentTargetKind kind,
        int targetId,
        CancellationToken ct)
    {
        var document = await documents.FindAsync(id, ct) ?? throw NotFound(id);

        if (kind == SupportingDocumentTargetKind.BankTransaction)
        {
            if (!await bankTransactions.ExistsAsync(targetId, ct))
            {
                throw new SupportingDocumentException(
                    SupportingDocumentErrorCode.TargetNotFound,
                    $"The bank transaction {targetId} does not exist.");
            }

            document.BankTransactionId = targetId;
            document.CashEntryId = null;
        }
        else
        {
            if (!await cashEntries.ExistsAsync(targetId, ct))
            {
                throw new SupportingDocumentException(
                    SupportingDocumentErrorCode.TargetNotFound,
                    $"The cash entry {targetId} does not exist.");
            }

            document.CashEntryId = targetId;
            document.BankTransactionId = null;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return (await queries.GetAsync(id, ct))!;
    }

    private static SupportingDocumentException NotFound(int id) =>
        new(SupportingDocumentErrorCode.NotFound,
            $"The supporting document {id} does not exist.");
}
