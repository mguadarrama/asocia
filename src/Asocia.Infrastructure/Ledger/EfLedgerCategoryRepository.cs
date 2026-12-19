using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ILedgerCategoryRepository sobre el AsociaDbContext del scope.
public sealed class EfLedgerCategoryRepository(AsociaDbContext db) : ILedgerCategoryRepository
{
    public Task<LedgerCategory?> FindAsync(int categoryId, CancellationToken ct = default) =>
        db.LedgerCategories.FirstOrDefaultAsync(c => c.Id == categoryId, ct);

    public Task<bool> NameExistsAsync(
        string name, int? exceptCategoryId = null, CancellationToken ct = default) =>
        exceptCategoryId is { } id
            ? db.LedgerCategories.AnyAsync(c => c.Id != id && c.Name == name, ct)
            : db.LedgerCategories.AnyAsync(c => c.Name == name, ct);

    public void Add(LedgerCategory category) => db.LedgerCategories.Add(category);
}
