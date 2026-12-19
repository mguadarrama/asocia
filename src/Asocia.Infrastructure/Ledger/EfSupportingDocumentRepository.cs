using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ISupportingDocumentRepository sobre el AsociaDbContext del scope.
public sealed class EfSupportingDocumentRepository(AsociaDbContext db) : ISupportingDocumentRepository
{
    public Task<SupportingDocument?> FindAsync(int documentId, CancellationToken ct = default) =>
        db.SupportingDocuments.FirstOrDefaultAsync(d => d.Id == documentId, ct);

    public void Add(SupportingDocument document) => db.SupportingDocuments.Add(document);

    public void Remove(SupportingDocument document) => db.SupportingDocuments.Remove(document);
}
