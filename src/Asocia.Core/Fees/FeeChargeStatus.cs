namespace Asocia.Core.Fees;

public enum FeeChargeStatus
{
    Pending,
    PartiallyPaid,
    Paid,
    Cancelled,
}

public sealed record FeeChargeState(FeeChargeStatus Status, decimal PendingAmount, bool IsOverdue);

public static class FeeChargeStatusCalculator
{
    public static FeeChargeState Compute(FeeCharge charge, IEnumerable<FeePayment> payments, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(charge);
        ArgumentNullException.ThrowIfNull(payments);

        if (charge.CancelledAtUtc is not null)
        {
            return new FeeChargeState(FeeChargeStatus.Cancelled, 0, false);
        }

        var paid = payments.Sum(p => p.Amount);
        var pending = charge.Amount - paid;

        if (pending <= 0)
        {
            return new FeeChargeState(FeeChargeStatus.Paid, 0, false);
        }

        var status = paid > 0 ? FeeChargeStatus.PartiallyPaid : FeeChargeStatus.Pending;
        return new FeeChargeState(status, pending, today > charge.DueDate);
    }
}
