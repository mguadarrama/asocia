using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ICashMovementRepository sobre el AsociaDbContext del scope.
public sealed class EfCashMovementRepository(AsociaDbContext db) : ICashMovementRepository
{
    public Task<CashEntry?> FindAsync(int entryId, CancellationToken ct = default) =>
        db.CashEntries.FirstOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<bool> ExistsAsync(int entryId, CancellationToken ct = default) =>
        db.CashEntries.AsNoTracking().AnyAsync(e => e.Id == entryId, ct);

    public void Add(CashEntry entry) => db.CashEntries.Add(entry);

    public void AddRange(IEnumerable<CashEntry> entries) => db.CashEntries.AddRange(entries);

    public void Remove(CashEntry entry) => db.CashEntries.Remove(entry);
}
