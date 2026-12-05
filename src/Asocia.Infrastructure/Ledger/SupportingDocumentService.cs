using Asocia.Core.Ledger;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Ledger;

// Justificantes de gastos e ingresos: ficheros en
// <DataPath>/uploads/documents con nombre aleatorio, unidos a un movimiento
// del banco o a un apunte de caja (uno u otro, nunca los dos). La ficha del
// movimiento se resuelve con sus includes; los nombres de los movimientos no
// se guardan en el justificante.
public sealed class SupportingDocumentService(
    AsociaDbContext db,
    TimeProvider time,
    IOptions<AsociaOptions> dataOptions,
    IOptions<SupportingDocumentOptions> documentOptions) : ISupportingDocumentService
{
    // Mas alla de esta distancia no se propone un movimiento.
    private const int ProposalWindowDays = 10;

    // Como mucho se proponen estos movimientos de cada tipo.
    private const int MaxProposalsPerKind = 10;

    private long MaxBytes => Math.Max(1, documentOptions.Value.MaxBytes);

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

        if (upload.BankTransactionId is { } bankId && !await BankTransactionExistsAsync(bankId, ct))
        {
            throw new SupportingDocumentException(
                SupportingDocumentErrorCode.TargetNotFound,
                $"The bank transaction {bankId} does not exist.");
        }

        if (upload.CashEntryId is { } cashId && !await CashEntryExistsAsync(cashId, ct))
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

        var directory = DocumentsDirectory();
        Directory.CreateDirectory(directory);
        var storedFileName = Guid.NewGuid().ToString("N")
            + SupportingDocumentFile.ExtensionFor(contentType);
        var path = Path.Combine(directory, storedFileName);

        await using (var file = new FileStream(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await file.WriteAsync(bytes, ct);
        }

        var document = new SupportingDocument
        {
            OriginalFileName = SafeOriginalName(upload.OriginalFileName),
            ContentType = contentType,
            SizeBytes = bytes.Length,
            StoredFileName = storedFileName,
            UploadedAtUtc = time.GetUtcNow().UtcDateTime,
            UploadedByMemberId = upload.UploadedByMemberId,
            Source = upload.Source,
            SenderEmail = CleanSenderEmail(upload.SenderEmail),
            Notes = CleanNotes(upload.Notes),
            Amount = upload.Amount,
            Date = upload.Date,
            BankTransactionId = upload.BankTransactionId,
            CashEntryId = upload.CashEntryId,
        };

        try
        {
            db.SupportingDocuments.Add(document);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            // Si la base de datos falla, el fichero no se queda huerfano.
            TryDeleteFile(path);
            throw;
        }

        return (await GetAsync(document.Id, ct))!;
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
        var document = await db.SupportingDocuments.FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw NotFound(id);

        document.BankTransactionId = null;
        document.CashEntryId = null;
        await db.SaveChangesAsync(ct);
        return (await GetAsync(id, ct))!;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var document = await db.SupportingDocuments.FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw NotFound(id);

        var path = FilePathOf(document.StoredFileName);
        db.SupportingDocuments.Remove(document);
        await db.SaveChangesAsync(ct);

        // Primero la base de datos: si el borrado falla, el fichero sigue
        // localizable. Si ya no esta, no es un error.
        TryDeleteFile(path);
    }

    public async Task<SupportingDocumentItem?> GetAsync(
        int id, CancellationToken ct = default)
    {
        var document = await Query().FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return null;
        }

        var items = await ToItemsAsync([document], ct);
        return items[0];
    }

    public async Task<SupportingDocumentFileContent?> OpenAsync(
        int id, CancellationToken ct = default)
    {
        var item = await GetAsync(id, ct);
        if (item is null)
        {
            return null;
        }

        var document = await db.SupportingDocuments
            .AsNoTracking()
            .FirstAsync(d => d.Id == id, ct);
        var path = FilePathOf(document.StoredFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return new SupportingDocumentFileContent(stream, item);
    }

    public async Task<IReadOnlyList<SupportingDocumentItem>> ListPendingAsync(
        CancellationToken ct = default)
    {
        var documents = await Query()
            .Where(d => d.BankTransactionId == null && d.CashEntryId == null)
            .OrderByDescending(d => d.UploadedAtUtc)
            .ThenByDescending(d => d.Id)
            .ToListAsync(ct);

        return await ToItemsAsync(documents, ct);
    }

    public async Task<IReadOnlyList<SupportingDocumentItem>> ListForBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default)
    {
        var documents = await Query()
            .Where(d => d.BankTransactionId == bankTransactionId)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        return await ToItemsAsync(documents, ct);
    }

    public async Task<IReadOnlyList<SupportingDocumentItem>> ListForCashEntryAsync(
        int cashEntryId, CancellationToken ct = default)
    {
        var documents = await Query()
            .Where(d => d.CashEntryId == cashEntryId)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        return await ToItemsAsync(documents, ct);
    }

    public async Task<IReadOnlyList<SupportingDocumentProposal>> ProposeAsync(
        int id, CancellationToken ct = default)
    {
        var document = await db.SupportingDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw NotFound(id);

        if (document.Amount is not { } amount || amount == 0 || document.Date is not { } date)
        {
            return [];
        }

        var absolute = Math.Abs(amount);
        var from = date.AddDays(-ProposalWindowDays);
        var to = date.AddDays(ProposalWindowDays);

        var bank = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BookingDate >= from && t.BookingDate <= to
                && (t.Amount == absolute || t.Amount == -absolute))
            .Select(t => new SupportingDocumentProposal(
                SupportingDocumentTargetKind.BankTransaction,
                t.Id,
                t.BookingDate,
                t.Amount,
                BankConcept(t.Movement, t.Details),
                t.BankAccount != null ? t.BankAccount.DisplayName : "",
                db.SupportingDocuments.Any(d => d.BankTransactionId == t.Id)))
            .ToListAsync(ct);

        var cash = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to
                && (e.Amount == absolute || e.Amount == -absolute))
            .Select(e => new SupportingDocumentProposal(
                SupportingDocumentTargetKind.CashEntry,
                e.Id,
                e.Date,
                e.Amount,
                e.Description,
                e.CashAccount != null ? e.CashAccount.Name : "",
                db.SupportingDocuments.Any(d => d.CashEntryId == e.Id)))
            .ToListAsync(ct);

        return bank
            .Concat(cash)
            .OrderBy(proposal => proposal.HasSupportingDocuments)
            .ThenBy(proposal => Math.Abs(proposal.Date.DayNumber - date.DayNumber))
            .ThenByDescending(proposal => proposal.Date)
            .ThenBy(proposal => proposal.Kind)
            .ThenBy(proposal => proposal.Id)
            .GroupBy(proposal => proposal.Kind)
            .SelectMany(group => group.Take(MaxProposalsPerKind))
            .ToList();
    }

    private async Task<SupportingDocumentItem> LinkAsync(
        int id,
        SupportingDocumentTargetKind kind,
        int targetId,
        CancellationToken ct)
    {
        var document = await db.SupportingDocuments.FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw NotFound(id);

        if (kind == SupportingDocumentTargetKind.BankTransaction)
        {
            if (!await BankTransactionExistsAsync(targetId, ct))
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
            if (!await CashEntryExistsAsync(targetId, ct))
            {
                throw new SupportingDocumentException(
                    SupportingDocumentErrorCode.TargetNotFound,
                    $"The cash entry {targetId} does not exist.");
            }

            document.CashEntryId = targetId;
            document.BankTransactionId = null;
        }

        await db.SaveChangesAsync(ct);
        return (await GetAsync(id, ct))!;
    }

    private IQueryable<SupportingDocument> Query() =>
        db.SupportingDocuments
            .AsNoTracking()
            .Include(d => d.BankTransaction)
                .ThenInclude(t => t!.BankAccount)
            .Include(d => d.CashEntry)
                .ThenInclude(e => e!.CashAccount);

    private async Task<IReadOnlyList<SupportingDocumentItem>> ToItemsAsync(
        IReadOnlyList<SupportingDocument> documents, CancellationToken ct)
    {
        if (documents.Count == 0)
        {
            return [];
        }

        var memberIds = documents
            .Where(d => d.UploadedByMemberId.HasValue)
            .Select(d => d.UploadedByMemberId!.Value)
            .Distinct()
            .ToList();

        var memberNames = new Dictionary<int, string>();
        if (memberIds.Count > 0)
        {
            var members = await db.Members
                .AsNoTracking()
                .Where(m => memberIds.Contains(m.Id))
                .Select(m => new { m.Id, m.FirstName, m.LastName })
                .ToListAsync(ct);

            foreach (var member in members)
            {
                memberNames[member.Id] = $"{member.FirstName} {member.LastName}".Trim();
            }
        }

        return documents.Select(document =>
        {
            string? uploadedBy = null;
            if (document.UploadedByMemberId is { } memberId)
            {
                memberNames.TryGetValue(memberId, out uploadedBy);
            }

            var kind = document.BankTransactionId is not null
                ? SupportingDocumentTargetKind.BankTransaction
                : document.CashEntryId is not null
                    ? SupportingDocumentTargetKind.CashEntry
                    : (SupportingDocumentTargetKind?)null;

            DateOnly? targetDate = null;
            decimal? targetAmount = null;
            string? targetLabel = null;
            int? targetId = null;

            if (document.BankTransaction is { } transaction)
            {
                targetId = transaction.Id;
                targetDate = transaction.BookingDate;
                targetAmount = transaction.Amount;
                targetLabel = BankConcept(transaction.Movement, transaction.Details);
            }
            else if (document.CashEntry is { } entry)
            {
                targetId = entry.Id;
                targetDate = entry.Date;
                targetAmount = entry.Amount;
                targetLabel = entry.Description;
            }

            return new SupportingDocumentItem(
                document.Id,
                document.OriginalFileName,
                document.ContentType,
                document.SizeBytes,
                document.UploadedAtUtc,
                uploadedBy,
                document.Source,
                document.SenderEmail,
                document.Notes,
                document.Amount,
                document.Date,
                document.Status,
                kind,
                targetId,
                targetDate,
                targetAmount,
                targetLabel);
        }).ToList();
    }

    private async Task<bool> BankTransactionExistsAsync(int id, CancellationToken ct) =>
        await db.BankTransactions.AsNoTracking().AnyAsync(t => t.Id == id, ct);

    private async Task<bool> CashEntryExistsAsync(int id, CancellationToken ct) =>
        await db.CashEntries.AsNoTracking().AnyAsync(e => e.Id == id, ct);

    private string DocumentsDirectory() =>
        Path.Combine(dataOptions.Value.DataPath, "uploads", "documents");

    private string FilePathOf(string storedFileName)
    {
        // El nombre guardado es el que generamos nosotros. Si alguien lo ha
        // manipulado en la base de datos, no se sale de la carpeta.
        var safe = Path.GetFileName(storedFileName);
        return Path.Combine(DocumentsDirectory(), safe);
    }

    // El nombre original solo se guarda en la base de datos: nunca se usa
    // como ruta. Se quita cualquier directorio que llegue del navegador.
    private static string SafeOriginalName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? "").Trim());
        if (name.Length == 0)
        {
            return "documento";
        }

        return name.Length <= 255 ? name : name[..255];
    }

    private static string? CleanSenderEmail(string? senderEmail)
    {
        var clean = (senderEmail ?? "").Trim().ToLowerInvariant();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= 320 ? clean : clean[..320];
    }

    private static string? CleanNotes(string? notes)
    {
        var clean = (notes ?? "").Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= 1000 ? clean : clean[..1000];
    }

    private static string BankConcept(string movement, string details)
    {
        var first = movement.Trim();
        var second = details.Trim();
        if (first.Length == 0)
        {
            return second;
        }

        return second.Length == 0 ? first : $"{first} - {second}";
    }

    private static SupportingDocumentException NotFound(int id) =>
        new(SupportingDocumentErrorCode.NotFound,
            $"The supporting document {id} does not exist.");

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // El registro ya no esta: un fichero que no se puede borrar no
            // puede tumbar la operacion.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
