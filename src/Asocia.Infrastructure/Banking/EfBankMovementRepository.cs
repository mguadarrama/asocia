using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Único adaptador EF del agregado BankTransaction: implementa el puerto de
// Banking (IBankMovementRepository) y el de Ledger
// (ILedgerBankTransactionRepository, clasificación y justificantes) sobre
// el AsociaDbContext del scope. Los movimientos salen con seguimiento.
public sealed class EfBankMovementRepository(AsociaDbContext db)
    : IBankMovementRepository, ILedgerBankTransactionRepository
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

    public async Task<IReadOnlyList<BankTransaction>> ListUnreviewedIncomesAsync(
        int bankAccountId, CancellationToken ct = default) =>
        await db.BankTransactions
            .Where(t => t.BankAccountId == bankAccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlySet<string>> ListKnownFingerprintsAsync(
        int bankAccountId, IReadOnlyCollection<string> fingerprints, CancellationToken ct = default)
    {
        var wanted = fingerprints.ToList();
        return (await db.BankTransactions
            .Where(t => t.BankAccountId == bankAccountId && wanted.Contains(t.Fingerprint))
            .Select(t => t.Fingerprint)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<BankMovementText>> ListMatchedTextsForMemberAsync(
        int memberId, int exceptTransactionId, CancellationToken ct = default) =>
        await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.Id != exceptTransactionId && t.Status == BankTransactionStatus.Matched)
            .Where(t => db.FeePayments.Any(p =>
                p.BankTransactionId == t.Id && p.FeeCharge!.MemberId == memberId))
            .Select(t => new BankMovementText(t.Movement, t.Details))
            .ToListAsync(ct);

    public void AddRange(IEnumerable<BankTransaction> transactions) =>
        db.BankTransactions.AddRange(transactions);
}
