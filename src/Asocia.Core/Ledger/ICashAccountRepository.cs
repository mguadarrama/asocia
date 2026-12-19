namespace Asocia.Core.Ledger;

// Puerto de salida del agregado CashAccount. Lo implementa
// EfCashAccountRepository sobre el AsociaDbContext del scope; los cambios se
// guardan con IUnitOfWork. Las cajas se devuelven con seguimiento.
public interface ICashAccountRepository
{
    Task<CashAccount?> FindAsync(int cashAccountId, CancellationToken ct = default);

    // Unicidad del nombre, sin contar exceptCashAccountId.
    Task<bool> NameExistsAsync(string name, int? exceptCashAccountId = null, CancellationToken ct = default);

    void Add(CashAccount account);
}
