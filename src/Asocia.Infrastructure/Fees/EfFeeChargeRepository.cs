using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// IFeeChargeRepository sobre el AsociaDbContext del scope. Todas las deudas
// salen con seguimiento y con sus pagos (los métodos de FeeCharge miran
// Payments).
public sealed class EfFeeChargeRepository(AsociaDbContext db) : IFeeChargeRepository
{
    private IQueryable<FeeCharge> WithPayments => db.FeeCharges.Include(c => c.Payments);

    public Task<FeeCharge?> FindAsync(int chargeId, CancellationToken ct = default) =>
        WithPayments.FirstOrDefaultAsync(c => c.Id == chargeId, ct);

    public Task<FeeCharge?> FindWithMemberAsync(int chargeId, CancellationToken ct = default) =>
        WithPayments
            .Include(c => c.Member)
            .FirstOrDefaultAsync(c => c.Id == chargeId, ct);

    public async Task<IReadOnlyList<FeeCharge>> ListByIdsAsync(
        IReadOnlyCollection<int> chargeIds, CancellationToken ct = default)
    {
        if (chargeIds.Count == 0)
        {
            return [];
        }

        var ids = chargeIds.Distinct().ToList();
        return await WithPayments.Where(c => ids.Contains(c.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FeeCharge>> ListByBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default) =>
        await WithPayments
            .Where(c => c.Payments.Any(p => p.BankTransactionId == bankTransactionId))
            .OrderBy(c => c.Id)
            .ToListAsync(ct);

    public Task<FeeCharge?> FindByPaymentAsync(int paymentId, CancellationToken ct = default) =>
        WithPayments.FirstOrDefaultAsync(c => c.Payments.Any(p => p.Id == paymentId), ct);

    public async Task<IReadOnlyList<FeeCharge>> ListWithMemberAsync(CancellationToken ct = default) =>
        await db.FeeCharges
            .Include(c => c.Member)
            .Include(c => c.Payments)
            .ToListAsync(ct);

    public Task<bool> IsPaymentLinkedToCashEntryAsync(int paymentId, CancellationToken ct = default) =>
        db.CashEntries.AnyAsync(e => e.FeePaymentId == paymentId, ct);

    public async Task<IReadOnlySet<int>> ListMemberIdsWithChargeAsync(
        int feeTypeId, DateOnly periodStart, CancellationToken ct = default) =>
        (await db.FeeCharges
            .Where(c => c.FeeTypeId == feeTypeId && c.PeriodStart == periodStart)
            .Select(c => c.MemberId)
            .ToListAsync(ct)).ToHashSet();

    public Task<bool> AnyForFeeTypeAsync(int feeTypeId, CancellationToken ct = default) =>
        db.FeeCharges.AnyAsync(c => c.FeeTypeId == feeTypeId, ct);

    public async Task<IReadOnlyList<FeeCharge>> ListRecurringAsync(
        int memberId, CancellationToken ct = default) =>
        await WithPayments
            .Where(c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart != null)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FeeCharge>> ListRecurringBetweenAsync(
        int memberId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await WithPayments
            .Where(c => c.MemberId == memberId && c.IsRecurring
                && c.PeriodStart != null && c.PeriodStart >= from && c.PeriodStart <= to)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FeeCharge>> ListActiveRecurringAsync(
        int memberId, CancellationToken ct = default) =>
        await WithPayments
            .Where(c => c.MemberId == memberId && c.IsRecurring
                && c.CancelledAtUtc == null && c.PeriodStart != null)
            .ToListAsync(ct);

    public Task<FeeCharge?> FindRecurringMonthAsync(
        int memberId, DateOnly month, CancellationToken ct = default) =>
        WithPayments.FirstOrDefaultAsync(
            c => c.MemberId == memberId && c.IsRecurring && c.PeriodStart == month, ct);

    public void Add(FeeCharge charge) => db.FeeCharges.Add(charge);

    public void RemovePayment(FeePayment payment) => db.FeePayments.Remove(payment);

    public void DiscardPendingAdds()
    {
        foreach (var entry in db.ChangeTracker.Entries<FeeCharge>()
            .Where(e => e.State == EntityState.Added)
            .ToList())
        {
            entry.State = EntityState.Detached;
        }
    }
}
