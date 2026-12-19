namespace Asocia.Core.Ledger;

// Puerto de salida de los apuntes de caja (CashEntry). Lo implementa
// EfCashMovementRepository sobre el AsociaDbContext del scope; los cambios
// se guardan con IUnitOfWork. Los apuntes se devuelven con seguimiento.
public interface ICashMovementRepository
{
    Task<CashEntry?> FindAsync(int entryId, CancellationToken ct = default);

    Task<bool> ExistsAsync(int entryId, CancellationToken ct = default);

    void Add(CashEntry entry);

    void AddRange(IEnumerable<CashEntry> entries);

    void Remove(CashEntry entry);
}
