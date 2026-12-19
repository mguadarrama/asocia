using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ICategoryRuleRepository sobre el AsociaDbContext del scope.
public sealed class EfCategoryRuleRepository(AsociaDbContext db) : ICategoryRuleRepository
{
    public Task<CategoryRule?> FindAsync(int ruleId, CancellationToken ct = default) =>
        db.CategoryRules.FirstOrDefaultAsync(r => r.Id == ruleId, ct);

    public Task<CategoryRule?> FindWithCategoryAsync(int ruleId, CancellationToken ct = default) =>
        db.CategoryRules
            .Include(r => r.Category)
            .FirstOrDefaultAsync(r => r.Id == ruleId, ct);

    public Task<CategoryRule?> FindByKeysAsync(
        string movementKey, string? detailsKey, CancellationToken ct = default) =>
        db.CategoryRules.FirstOrDefaultAsync(r =>
            r.MovementKey == movementKey && r.DetailsKey == detailsKey, ct);

    public async Task<IReadOnlyList<CategoryRule>> ListWithCategoryUntrackedAsync(
        CancellationToken ct = default) =>
        await db.CategoryRules
            .Include(r => r.Category)
            .AsNoTracking()
            .ToListAsync(ct);

    public void Add(CategoryRule rule) => db.CategoryRules.Add(rule);

    public void Remove(CategoryRule rule) => db.CategoryRules.Remove(rule);
}
