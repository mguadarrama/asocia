using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// IFeeTypeRepository sobre el AsociaDbContext del scope.
public sealed class EfFeeTypeRepository(AsociaDbContext db) : IFeeTypeRepository
{
    public Task<FeeType?> FindAsync(int feeTypeId, CancellationToken ct = default) =>
        db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, ct);

    public void Add(FeeType feeType) => db.FeeTypes.Add(feeType);

    public void Remove(FeeType feeType) => db.FeeTypes.Remove(feeType);
}
