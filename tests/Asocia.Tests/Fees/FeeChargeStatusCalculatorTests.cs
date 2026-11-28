using Asocia.Core.Fees;
using Asocia.Tests.Support;

namespace Asocia.Tests.Fees;

public sealed class FeeChargeStatusCalculatorTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private static FeeCharge Charge(decimal amount = 60, DateOnly? dueDate = null) =>
        TestData.FeeCharge(memberId: 1, feeTypeId: 1, amount: amount, dueDate: dueDate ?? new DateOnly(2027, 3, 31));

    private static FeePayment Payment(decimal amount) =>
        TestData.FeePayment(feeChargeId: 1, amount: amount);

    [Fact]
    public void WithoutPayments_BeforeDueDate_IsPending()
    {
        var state = FeeChargeStatusCalculator.Compute(Charge(dueDate: new DateOnly(2027, 4, 10)), [], Today);

        Assert.Equal(FeeChargeStatus.Pending, state.Status);
        Assert.Equal(60, state.PendingAmount);
        Assert.False(state.IsOverdue);
    }

    [Fact]
    public void WithoutPayments_AfterDueDate_IsPendingAndOverdue()
    {
        var state = FeeChargeStatusCalculator.Compute(Charge(dueDate: new DateOnly(2027, 3, 30)), [], Today);

        Assert.Equal(FeeChargeStatus.Pending, state.Status);
        Assert.Equal(60, state.PendingAmount);
        Assert.True(state.IsOverdue);
    }

    [Fact]
    public void WithPartialPayment_IsPartiallyPaid()
    {
        var state = FeeChargeStatusCalculator.Compute(Charge(dueDate: new DateOnly(2027, 4, 10)), [Payment(25)], Today);

        Assert.Equal(FeeChargeStatus.PartiallyPaid, state.Status);
        Assert.Equal(35, state.PendingAmount);
        Assert.False(state.IsOverdue);
    }

    [Fact]
    public void WithPartialPayment_AfterDueDate_IsPartiallyPaidAndOverdue()
    {
        var state = FeeChargeStatusCalculator.Compute(
            Charge(dueDate: new DateOnly(2027, 3, 30)),
            [Payment(25)],
            Today);

        Assert.Equal(FeeChargeStatus.PartiallyPaid, state.Status);
        Assert.Equal(35, state.PendingAmount);
        Assert.True(state.IsOverdue);
    }

    [Fact]
    public void WithFullPayment_IsPaid()
    {
        var state = FeeChargeStatusCalculator.Compute(Charge(), [Payment(20), Payment(40)], new DateOnly(2027, 5, 10));

        Assert.Equal(FeeChargeStatus.Paid, state.Status);
        Assert.Equal(0, state.PendingAmount);
        Assert.False(state.IsOverdue);
    }

    [Fact]
    public void WithOverpayment_IsPaid_WithoutNegativePending()
    {
        var state = FeeChargeStatusCalculator.Compute(Charge(), [Payment(80)], Today);

        Assert.Equal(FeeChargeStatus.Paid, state.Status);
        Assert.Equal(0, state.PendingAmount);
        Assert.False(state.IsOverdue);
    }

    [Fact]
    public void WhenCancelled_IsCancelled_EvenIfOverdueOrUnpaid()
    {
        var charge = Charge(dueDate: new DateOnly(2027, 3, 30));
        charge.CancelledAtUtc = new DateTime(2027, 3, 15, 12, 0, 0, DateTimeKind.Utc);

        var state = FeeChargeStatusCalculator.Compute(charge, [], Today);

        Assert.Equal(FeeChargeStatus.Cancelled, state.Status);
        Assert.Equal(0, state.PendingAmount);
        Assert.False(state.IsOverdue);
    }
}
