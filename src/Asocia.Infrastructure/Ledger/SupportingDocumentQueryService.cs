using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de los justificantes: fichas, listados, descarga y propuestas de
// movimiento. La ficha del movimiento se resuelve con sus includes; los
// nombres de los movimientos no se guardan en el justificante.
public sealed class SupportingDocumentQueryService(
    AsociaDbContext db,
    IDocumentStorage storage) : ISupportingDocumentQueryService
{
    // Mas alla de esta distancia no se propone un movimiento.
    private const int ProposalWindowDays = 10;

    // Como mucho se proponen estos movimientos de cada tipo.
    private const int MaxProposalsPerKind = 10;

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
        var stream = storage.OpenRead(document.StoredFileName);
        return stream is null ? null : new SupportingDocumentFileContent(stream, item);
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
                LedgerRules.BankConcept(t.Movement, t.Details),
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
                targetLabel = LedgerRules.BankConcept(transaction.Movement, transaction.Details);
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

    private static SupportingDocumentException NotFound(int id) =>
        new(SupportingDocumentErrorCode.NotFound,
            $"The supporting document {id} does not exist.");
}
