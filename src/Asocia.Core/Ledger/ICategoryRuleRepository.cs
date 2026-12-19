namespace Asocia.Core.Ledger;

// Puerto de salida del agregado CategoryRule. Lo implementa
// EfCategoryRuleRepository sobre el AsociaDbContext del scope; los cambios se
// guardan con IUnitOfWork. Los «Find…» devuelven reglas con seguimiento.
public interface ICategoryRuleRepository
{
    Task<CategoryRule?> FindAsync(int ruleId, CancellationToken ct = default);

    // La regla con su categoría cargada.
    Task<CategoryRule?> FindWithCategoryAsync(int ruleId, CancellationToken ct = default);

    // La regla con esas claves (detailsKey null: la que solo mira Moviment).
    Task<CategoryRule?> FindByKeysAsync(string movementKey, string? detailsKey, CancellationToken ct = default);

    // Todas las reglas con su categoría, sin seguimiento (para sugerir).
    Task<IReadOnlyList<CategoryRule>> ListWithCategoryUntrackedAsync(CancellationToken ct = default);

    void Add(CategoryRule rule);

    void Remove(CategoryRule rule);
}
