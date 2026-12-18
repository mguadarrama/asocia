using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Fees.UseCases;

// RecurringFeeService de Core con repositorios falsos. RecurringFeeServiceTests
// y MonthlyChargeInvariantTests prueban lo mismo contra SQLite.
public sealed class RecurringFeeUseCaseTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly FeesWorld _world = new();

    private Member MonthlyMember(int id, DateOnly joinedOn, decimal? ownAmount = null, int feeTypeId = 1)
    {
        var member = _world.Members.AddMember(id, joinedOn: joinedOn);
        member.RecurringFeeTypeId = feeTypeId;
        member.RecurringFeeAmount = ownAmount;
        return member;
    }

    private List<DateOnly> Months(int memberId) =>
        _world.Charges.Charges
            .Where(c => c.MemberId == memberId && c.IsRecurring)
            .Select(c => c.PeriodStart!.Value)
            .Order()
            .ToList();

    [Fact]
    public async Task EnsureCharges_CreatesFromJoinMonthToNextMonthAndIsIdempotent()
    {
        _world.FeeTypes.AddType(1, amount: 25m, dueDay: 31);
        MonthlyMember(1, new DateOnly(2027, 1, 20));
        MonthlyMember(2, new DateOnly(2027, 3, 1), ownAmount: 12.5m);

        var created = await _world.RecurringFeeService().EnsureChargesAsync(Today);

        Assert.Equal(5 + 3, created);
        Assert.Equal(
            [new(2027, 1, 1), new(2027, 2, 1), new(2027, 3, 1), new(2027, 4, 1), new(2027, 5, 1)],
            Months(1));
        var february = _world.Charges.Charges.Single(c => c.MemberId == 1 && c.PeriodStart == new DateOnly(2027, 2, 1));
        Assert.Equal("2027-02", february.Concept);
        Assert.Equal(new DateOnly(2027, 2, 28), february.PeriodEnd);
        Assert.Equal(new DateOnly(2027, 2, 28), february.DueDate);
        Assert.Equal(25m, february.Amount);
        Assert.All(_world.Charges.Charges.Where(c => c.MemberId == 2), c => Assert.Equal(12.5m, c.Amount));

        Assert.Equal(0, await _world.RecurringFeeService().EnsureChargesAsync(Today));
    }

    [Fact]
    public async Task EnsureCharges_SkipsSystemAccountsAndInactiveTypes()
    {
        _world.FeeTypes.AddType(1, active: false);
        _world.FeeTypes.AddType(2);
        MonthlyMember(1, new DateOnly(2027, 1, 1));
        var system = _world.Members.AddMember(2, systemAccount: true, joinedOn: new DateOnly(2027, 1, 1));
        system.RecurringFeeTypeId = 2;

        Assert.Equal(0, await _world.RecurringFeeService().EnsureChargesAsync(Today));
        Assert.Empty(_world.Charges.Charges);
    }

    [Fact]
    public async Task EnsureCharges_StopsAtLeaveMonthAndReactivatesOnlyMonthsCancelledByLeave()
    {
        _world.FeeTypes.AddType(1);
        var member = MonthlyMember(1, new DateOnly(2027, 1, 10));
        member.LeftOn = new DateOnly(2027, 3, 15);
        var byLeave = _world.Charge(1, periodStart: new DateOnly(2027, 2, 1), recurring: true);
        byLeave.CancelledAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        byLeave.CancelReason = FeeCancelReasons.AfterLeave;
        var manual = _world.Charge(1, periodStart: new DateOnly(2027, 1, 1), recurring: true);
        manual.CancelledAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        manual.CancelReason = "A mà";

        var created = await _world.RecurringFeeService().EnsureChargesAsync(Today);

        Assert.Equal(1, created);
        Assert.Equal([new(2027, 1, 1), new(2027, 2, 1), new(2027, 3, 1)], Months(1));
        Assert.Null(byLeave.CancelledAtUtc);
        Assert.Equal("A mà", manual.CancelReason);
    }

    [Fact]
    public async Task EnsureCharges_ConcurrentInsert_IsIgnored()
    {
        _world.FeeTypes.AddType(1);
        MonthlyMember(1, new DateOnly(2027, 4, 1));
        _world.Charges.BeforeNextSave = () => _world.Charges.AddSaved(new FeeCharge
        {
            MemberId = 1, FeeTypeId = 1, IsRecurring = true, PeriodStart = new DateOnly(2027, 4, 1),
        });

        Assert.Equal(0, await _world.RecurringFeeService().EnsureChargesAsync(Today));
        Assert.Equal(1, _world.Charges.DiscardCalls);
        Assert.Equal([new DateOnly(2027, 4, 1)], Months(1));
    }

    [Fact]
    public async Task EnsureMonthCharge_ConcurrentInsert_ReturnsTheExistingOne()
    {
        _world.FeeTypes.AddType(1);
        MonthlyMember(1, new DateOnly(2027, 1, 1));
        FeeCharge? winner = null;
        _world.Charges.BeforeNextSave = () => winner = _world.Charges.AddSaved(new FeeCharge
        {
            MemberId = 1, FeeTypeId = 1, IsRecurring = true, PeriodStart = new DateOnly(2027, 6, 1), Amount = 20m,
        });

        var charge = await _world.RecurringFeeService().EnsureMonthChargeAsync(1, new DateOnly(2027, 6, 18));

        Assert.Same(winner, charge);
        Assert.Equal([new DateOnly(2027, 6, 1)], Months(1));
    }

    [Fact]
    public async Task EnsureMonthCharge_ExistingWithOtherTypeOrCancelledByLeave_IsReused()
    {
        _world.FeeTypes.AddType(1);
        MonthlyMember(1, new DateOnly(2027, 1, 1));
        var other = _world.Charge(1, feeTypeId: 2, periodStart: new DateOnly(2027, 2, 1), recurring: true);
        other.CancelledAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        other.CancelReason = FeeCancelReasons.AfterLeave;

        var charge = await _world.RecurringFeeService().EnsureMonthChargeAsync(1, new DateOnly(2027, 2, 1));

        Assert.Same(other, charge);
        Assert.Null(other.CancelledAtUtc);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task EnsureMonthCharge_OutsideMembership_IsRejected()
    {
        _world.FeeTypes.AddType(1);
        MonthlyMember(1, new DateOnly(2027, 3, 1));

        var error = await Assert.ThrowsAsync<FeeChargeOutsideMembershipException>(
            () => _world.RecurringFeeService().EnsureMonthChargeAsync(1, new DateOnly(2027, 2, 1)));

        Assert.Equal(new DateOnly(2027, 2, 1), error.Month);
        Assert.Empty(_world.Charges.Charges);
    }

    [Fact]
    public async Task LoadRecurring_RejectsUnknownSystemAccountAndMembersWithoutValidFee()
    {
        _world.FeeTypes.AddType(1, active: false);
        _world.Members.AddMember(1);
        var system = _world.Members.AddMember(2, systemAccount: true);
        system.RecurringFeeTypeId = 1;
        MonthlyMember(3, new DateOnly(2027, 1, 1));
        var service = _world.RecurringFeeService();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetMonthOptionsAsync(9, Today));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetMonthOptionsAsync(1, Today));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetMonthOptionsAsync(2, Today));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetMonthOptionsAsync(3, Today));
        await Assert.ThrowsAsync<ArgumentException>(() => service.OrderChargesForAmountAsync(3, Today, 0m));
    }

    [Fact]
    public async Task SuggestMonth_WithoutCharge_CreatesTheProposedMonth()
    {
        _world.FeeTypes.AddType(1, amount: 20m, earlyPaymentDays: 0);
        MonthlyMember(1, new DateOnly(2027, 1, 1));

        var suggested = await _world.RecurringFeeService().SuggestMonthAsync(1, new DateOnly(2027, 3, 12));

        Assert.Equal(new DateOnly(2027, 3, 1), suggested.PeriodStart);
        Assert.Equal(20m, suggested.PendingAmount);
        var created = Assert.Single(_world.Charges.Charges);
        Assert.Equal(created.Id, suggested.ChargeId);
    }

    [Fact]
    public async Task OrderChargesForAmount_StartsWithChosenMonthThenOldestPending()
    {
        _world.FeeTypes.AddType(1, amount: 20m);
        MonthlyMember(1, new DateOnly(2027, 1, 1));
        var january = _world.Charge(1, periodStart: new DateOnly(2027, 1, 1), recurring: true);
        var february = _world.Charge(1, periodStart: new DateOnly(2027, 2, 1), recurring: true, payments: [20m]);
        var march = _world.Charge(1, periodStart: new DateOnly(2027, 3, 1), recurring: true);

        var order = await _world.RecurringFeeService().OrderChargesForAmountAsync(1, new DateOnly(2027, 3, 15), 40m);

        Assert.Equal([march.Id, january.Id], order);
        Assert.DoesNotContain(february.Id, order);
    }
}
