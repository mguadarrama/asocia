using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de las categorías para la página y los formularios.
public sealed class LedgerCategoryQueryService(AsociaDbContext db) : ILedgerCategoryQueryService
{
    public async Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(
        CancellationToken ct = default) =>
        await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

    public async Task<LedgerCategoryItem?> GetAsync(
        int id, CancellationToken ct = default)
    {
        var category = await db.LedgerCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        return category is null ? null : LedgerCategoryItem.From(category);
    }

    public async Task<int> GetNextSortOrderAsync(
        LedgerCategoryKind kind, CancellationToken ct = default)
    {
        var max = await db.LedgerCategories
            .Where(c => c.Kind == kind)
            .Select(c => (int?)c.SortOrder)
            .MaxAsync(ct);
        return (max ?? 0) + 10;
    }
}
