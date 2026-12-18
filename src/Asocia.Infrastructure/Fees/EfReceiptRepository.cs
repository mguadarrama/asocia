using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// IReceiptRepository sobre el AsociaDbContext del scope.
public sealed class EfReceiptRepository(AsociaDbContext db) : IReceiptRepository
{
    public Task<Receipt?> FindAsync(int receiptId, CancellationToken ct = default) =>
        db.Receipts.FirstOrDefaultAsync(r => r.Id == receiptId, ct);

    public async Task<IReadOnlyList<Receipt>> ListByChargeAsync(int chargeId, CancellationToken ct = default) =>
        await db.Receipts.Where(r => r.FeeChargeId == chargeId).ToListAsync(ct);

    public async Task<IReadOnlyList<Receipt>> ListAllAsync(CancellationToken ct = default) =>
        await db.Receipts.ToListAsync(ct);

    public async Task<int> NextSequenceAsync(int year, CancellationToken ct = default)
    {
        var max = await db.Receipts
            .Where(r => r.Year == year)
            .MaxAsync(r => (int?)r.Sequence, ct);
        return (max ?? 0) + 1;
    }

    public void Add(Receipt receipt) => db.Receipts.Add(receipt);
}
