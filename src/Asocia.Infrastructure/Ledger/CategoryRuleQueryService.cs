using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de las reglas aprendidas para la página Rules.
public sealed class CategoryRuleQueryService(AsociaDbContext db) : ICategoryRuleQueryService
{
    public async Task<IReadOnlyList<CategoryRuleRow>> GetRulesAsync(
        CancellationToken ct = default)
    {
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        var rules = await db.CategoryRules
            .AsNoTracking()
            .Include(r => r.Category)
            .OrderBy(r => r.MovementKey)
            .ThenBy(r => r.DetailsKey)
            .ToListAsync(ct);

        return rules
            .Select(rule => new CategoryRuleRow(
                new CategoryRuleItem(
                    rule.Id,
                    rule.MovementKey,
                    rule.DetailsKey,
                    rule.CategoryId,
                    rule.Category is null ? null : LedgerCategoryItem.From(rule.Category)),
                rule.Category is null
                    ? []
                    : categories
                        .Where(c => rule.Category.Kind == LedgerCategoryKind.Transfer
                            || c.Kind == rule.Category.Kind
                            || c.Kind == LedgerCategoryKind.Transfer)
                        .Select(LedgerCategoryItem.From)
                        .ToList()))
            .ToList();
    }
}
