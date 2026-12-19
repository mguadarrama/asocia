namespace Asocia.Core.Ledger;

// Puerto de salida del agregado LedgerCategory. Lo implementa
// EfLedgerCategoryRepository sobre el AsociaDbContext del scope; los cambios
// se guardan con IUnitOfWork. Las categorías se devuelven con seguimiento.
public interface ILedgerCategoryRepository
{
    Task<LedgerCategory?> FindAsync(int categoryId, CancellationToken ct = default);

    // Unicidad del nombre, sin contar exceptCategoryId.
    Task<bool> NameExistsAsync(string name, int? exceptCategoryId = null, CancellationToken ct = default);

    void Add(LedgerCategory category);
}
