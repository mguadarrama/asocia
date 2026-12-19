namespace Asocia.Core.Ledger;

// Lecturas de las categorías (adaptador de lectura en Infrastructure). El
// caso de uso LedgerCategoryService las reenvía tal cual.
public interface ILedgerCategoryQueryService
{
    // Todas las categorías, por tipo, orden y nombre.
    Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(CancellationToken ct = default);

    Task<LedgerCategoryItem?> GetAsync(int id, CancellationToken ct = default);

    // Siguiente hueco de orden para el tipo (el máximo más 10).
    Task<int> GetNextSortOrderAsync(LedgerCategoryKind kind, CancellationToken ct = default);
}
