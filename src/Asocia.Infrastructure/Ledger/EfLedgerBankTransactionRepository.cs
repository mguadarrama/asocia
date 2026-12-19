using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ILedgerBankTransactionRepository sobre el AsociaDbContext del scope.
public sealed class EfLedgerBankTransactionRepository(AsociaDbContext db)
    : ILedgerBankTransactionRepository
{
    public Task<BankTransaction?> FindAsync(int transactionId, CancellationToken ct = default) =>
        db.BankTransactions.FirstOrDefaultAsync(t => t.Id == transactionId, ct);

    public Task<bool> ExistsAsync(int transactionId, CancellationToken ct = default) =>
        db.BankTransactions.AsNoTracking().AnyAsync(t => t.Id == transactionId, ct);

    public async Task<IReadOnlyList<BankTransaction>> ListPendingCategorizationAsync(
        CancellationToken ct = default) =>
        await db.BankTransactions
            .Where(t => (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
                || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee))
            .ToListAsync(ct);
}
