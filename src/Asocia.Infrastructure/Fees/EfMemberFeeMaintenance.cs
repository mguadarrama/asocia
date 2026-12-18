using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// IMemberFeeMaintenance sobre el AsociaDbContext del scope. La anulación
// pasa por IFeeChargeService.CancelAsync, que reutiliza la transacción
// abierta si la hay (la de la baja).
public sealed class EfMemberFeeMaintenance(
    AsociaDbContext db, IFeeChargeService fees) : IMemberFeeMaintenance
{
    // Motivo con el que quedan anulados los meses de cuota posteriores a
    // una baja.
    private const string CancelledAfterLeaveReason = FeeCancelReasons.AfterLeave;

    public Task<bool> IsActiveMonthlyFeeTypeAsync(int feeTypeId, CancellationToken ct = default) =>
        db.FeeTypes.AnyAsync(
            t => t.Id == feeTypeId
                && t.IsActive
                && t.Kind == FeeKind.Periodic
                && t.Period == FeePeriod.Monthly,
            ct);

    public async Task CancelMonthlyChargesAfterLeaveAsync(
        int memberId, DateOnly leftOn, CancellationToken ct = default)
    {
        var firstOfLeaveMonth = new DateOnly(leftOn.Year, leftOn.Month, 1);
        var chargeIds = await db.FeeCharges
            .Where(c => c.MemberId == memberId
                && c.IsRecurring
                && c.PeriodStart != null
                && c.PeriodStart > firstOfLeaveMonth
                && c.CancelledAtUtc == null
                && !c.Payments.Any())
            .Select(c => c.Id)
            .ToListAsync(ct);

        foreach (var chargeId in chargeIds)
        {
            await fees.CancelAsync(chargeId, CancelledAfterLeaveReason, ct);
        }
    }

    public async Task ReactivateMonthlyChargesWithinMembershipAsync(
        int memberId, DateOnly joinedOn, DateOnly? leftOn, CancellationToken ct = default)
    {
        var start = new DateOnly(joinedOn.Year, joinedOn.Month, 1);
        var end = leftOn.HasValue
            ? new DateOnly(leftOn.Value.Year, leftOn.Value.Month, 1)
            : (DateOnly?)null;

        var charges = await db.FeeCharges
            .Where(c => c.MemberId == memberId
                && c.IsRecurring
                && c.CancelledAtUtc != null
                && c.CancelReason == CancelledAfterLeaveReason
                && c.PeriodStart != null
                && c.PeriodStart >= start)
            .ToListAsync(ct);

        var activeMonths = await db.FeeCharges
            .Where(c => c.MemberId == memberId
                && c.IsRecurring
                && c.CancelledAtUtc == null
                && c.PeriodStart != null)
            .Select(c => c.PeriodStart!.Value)
            .ToListAsync(ct);

        foreach (var charge in charges)
        {
            var month = charge.PeriodStart!.Value;
            if ((end.HasValue && month > end.Value) || activeMonths.Contains(month))
            {
                continue;
            }

            charge.CancelledAtUtc = null;
            charge.CancelReason = null;
        }
    }
}
