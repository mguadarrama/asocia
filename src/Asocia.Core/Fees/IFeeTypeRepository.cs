namespace Asocia.Core.Fees;

// Puerto de salida del agregado FeeType. Lo implementa EfFeeTypeRepository
// sobre el AsociaDbContext del scope; los cambios se guardan con
// IUnitOfWork. Los tipos se devuelven con seguimiento.
public interface IFeeTypeRepository
{
    Task<FeeType?> FindAsync(int feeTypeId, CancellationToken ct = default);

    void Add(FeeType feeType);

    void Remove(FeeType feeType);
}
