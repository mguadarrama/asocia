using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.Rules;

// Métodos de FeeCharge y reglas puras de FeeRules que añade la tarea 273,
// sin base de datos.
public sealed class FeeChargeBehaviourTests
{
    private static readonly DateTime Now = new(2027, 4, 1, 10, 0, 0, DateTimeKind.Utc);

    private static FeeCharge Month(int month, string? cancelReason = null, decimal paid = 0m, bool recurring = true)
    {
        var start = new DateOnly(2027, month, 1);
        var charge = new FeeCharge
        {
            Id = month,
            MemberId = 1,
            PeriodStart = start,
            Amount = 20m,
            IsRecurring = recurring,
            CancelledAtUtc = cancelReason is null ? null : Now.AddDays(-30),
            CancelReason = cancelReason,
        };
        if (paid > 0)
        {
            charge.Payments.Add(new FeePayment { Id = 100 + month, Amount = paid });
        }

        return charge;
    }

    [Fact]
    public void RecordPayment_AddsPaymentWithCleanNotes()
    {
        var charge = Month(3, paid: 5m);

        var payment = charge.RecordPayment(15m, new DateOnly(2027, 3, 2), PaymentMethod.Cash, 7, 3, "  nota ", false, Now);

        Assert.Contains(payment, charge.Payments);
        Assert.Equal(3, payment.FeeChargeId);
        Assert.Equal("nota", payment.Notes);
        Assert.Equal(7, payment.BankTransactionId);
        Assert.Equal(3, payment.RecordedByMemberId);
        Assert.Equal(Now, payment.RecordedAtUtc);
        Assert.Equal(20m, charge.PaidAmount());
    }

    [Fact]
    public void RecordPayment_OverPendingOrCancelled_IsRejected()
    {
        var charge = Month(3, paid: 15m);
        var cancelled = Month(4, cancelReason: "A mà");

        var error = Assert.Throws<FeeOverpaymentException>(
            () => charge.RecordPayment(6m, new DateOnly(2027, 3, 2), PaymentMethod.Cash, null, null, null, false, Now));
        Assert.Throws<InvalidOperationException>(
            () => cancelled.RecordPayment(1m, new DateOnly(2027, 3, 2), PaymentMethod.Cash, null, null, null, true, Now));

        Assert.Equal(5m, error.Pending);
        Assert.Single(charge.Payments);
        Assert.Empty(cancelled.Payments);
    }

    [Fact]
    public void Cancel_WithPaymentsOrTwice_IsRejected()
    {
        var paid = Month(3, paid: 1m);
        var free = Month(4);

        Assert.Throws<FeeValidationException>(() => paid.Cancel("Motiu", Now));
        free.Cancel("Motiu", Now);
        Assert.Throws<InvalidOperationException>(() => free.Cancel("Motiu", Now));

        Assert.Null(paid.CancelledAtUtc);
        Assert.Equal(Now, free.CancelledAtUtc);
        Assert.Equal("Motiu", free.CancelReason);
    }

    [Fact]
    public void RemovePayment_BankOrCashLinked_IsRejected()
    {
        var charge = Month(3, paid: 5m);
        var payment = charge.Payments.Single();

        Assert.Throws<CashPaymentRemovalException>(() => charge.RemovePayment(payment.Id, linkedToCashEntry: true));
        payment.BankTransactionId = 9;
        Assert.Throws<BankPaymentRemovalException>(() => charge.RemovePayment(payment.Id, linkedToCashEntry: true));
        Assert.Throws<KeyNotFoundException>(() => charge.RemovePayment(999, linkedToCashEntry: false));
        Assert.Single(charge.Payments);

        payment.BankTransactionId = null;
        Assert.Same(payment, charge.RemovePayment(payment.Id, linkedToCashEntry: false));
        Assert.Empty(charge.Payments);
    }

    [Fact]
    public void ReactivateAfterLeave_OnlyTouchesMonthsCancelledByLeave()
    {
        var byLeave = Month(3, FeeCancelReasons.AfterLeave);
        var manual = Month(4, "A mà");

        Assert.True(byLeave.ReactivateAfterLeave());
        Assert.False(manual.ReactivateAfterLeave());

        Assert.Null(byLeave.CancelledAtUtc);
        Assert.Null(byLeave.CancelReason);
        Assert.Equal("A mà", manual.CancelReason);
    }

    [Theory]
    [InlineData(true, FeeKind.Periodic, FeePeriod.Monthly, true)]
    [InlineData(false, FeeKind.Periodic, FeePeriod.Monthly, false)]
    [InlineData(true, FeeKind.Periodic, FeePeriod.Annual, false)]
    [InlineData(true, FeeKind.Extraordinary, FeePeriod.None, false)]
    public void IsAssignableMonthlyFeeType(bool active, FeeKind kind, FeePeriod period, bool expected)
    {
        var feeType = new FeeType { IsActive = active, Kind = kind, Period = period };

        Assert.Equal(expected, FeeRules.IsAssignableMonthlyFeeType(feeType));
        Assert.False(FeeRules.IsAssignableMonthlyFeeType(null));
    }

    [Fact]
    public void MonthlyChargesToCancelAfterLeave_KeepsLeaveMonthPaidCancelledAndNonRecurring()
    {
        var leaveMonth = Month(3);
        var after = Month(4);
        var afterPaid = Month(5, paid: 1m);
        var afterCancelled = Month(6, "A mà");
        var notRecurring = Month(7, recurring: false);

        var result = FeeRules.MonthlyChargesToCancelAfterLeave(
            [leaveMonth, after, afterPaid, afterCancelled, notRecurring], new DateOnly(2027, 3, 31));

        Assert.Equal([after], result);
    }

    [Fact]
    public void MonthlyChargesToReactivate_WithinMembershipAndWithoutActiveDuplicate()
    {
        var beforeJoin = Month(1, FeeCancelReasons.AfterLeave);
        var inside = Month(3, FeeCancelReasons.AfterLeave);
        var manual = Month(4, "A mà");
        var duplicated = Month(5, FeeCancelReasons.AfterLeave);
        var active = Month(5);
        active.Id = 55;
        var leaveMonth = Month(6, FeeCancelReasons.AfterLeave);
        var afterLeave = Month(7, FeeCancelReasons.AfterLeave);
        List<FeeCharge> all = [beforeJoin, inside, manual, duplicated, active, leaveMonth, afterLeave];

        var bounded = FeeRules.MonthlyChargesToReactivate(all, new DateOnly(2027, 2, 15), new DateOnly(2027, 6, 30));
        var open = FeeRules.MonthlyChargesToReactivate(all, new DateOnly(2027, 2, 15), null);

        Assert.Equal([inside, leaveMonth], bounded);
        Assert.Equal([inside, leaveMonth, afterLeave], open);
    }
}
