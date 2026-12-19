using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.UseCases;

// FeeTypeService de Core con repositorios falsos. FeeTypeServiceTests
// prueba con SQLite el guardado, las consultas y la asignación de punta a
// punta.
public sealed class FeeTypeUseCaseTests
{
    private readonly FeesWorld _world = new();

    [Fact]
    public async Task Create_NormalizesAndStoresActiveType()
    {
        var summary = await _world.FeeTypeService().CreateAsync(new FeeTypeCommand(
            "  Quota anual ", FeeKind.Periodic, FeePeriod.Annual, 60m, "  ", 3, 1));

        var stored = Assert.Single(_world.FeeTypes.Types);
        Assert.Equal("Quota anual", stored.Name);
        Assert.True(stored.IsActive);
        Assert.Null(stored.Description);
        Assert.Equal(FeeRules.DefaultDueDay, stored.DueDay);
        Assert.Equal(FeeRules.DefaultEarlyPaymentDays, stored.EarlyPaymentDays);
        Assert.Equal(stored.Id, summary.Id);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(" ", FeeKind.Periodic, FeePeriod.Annual, 60, 10, FeeRuleCode.TypeNameRequired)]
    [InlineData("Quota", FeeKind.Periodic, FeePeriod.None, 60, 10, FeeRuleCode.TypePeriodRequired)]
    [InlineData("Quota", FeeKind.Entry, FeePeriod.Annual, 60, 10, FeeRuleCode.TypePeriodMustBeNone)]
    [InlineData("Quota", FeeKind.Periodic, FeePeriod.Annual, 0.004, 10, FeeRuleCode.TypeAmountTooManyDecimals)]
    [InlineData("Quota", FeeKind.Periodic, FeePeriod.Monthly, 60, 29, FeeRuleCode.TypeDueDayRange)]
    public async Task Create_Invalid_IsRejectedWithoutSaving(
        string name, FeeKind kind, FeePeriod period, double amount, int dueDay, FeeRuleCode expected)
    {
        var error = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeTypeService().CreateAsync(
            new FeeTypeCommand(name, kind, period, (decimal)amount, null, dueDay, 5)));

        Assert.Contains(error.Violations, v => v.Code == expected);
        Assert.Empty(_world.FeeTypes.Types);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_UnknownOrInvalid_IsRejectedWithoutSaving()
    {
        _world.FeeTypes.AddType(1);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _world.FeeTypeService().UpdateAsync(
            9, new FeeTypeCommand("Quota", FeeKind.Periodic, FeePeriod.Monthly, 10m, null, 10, 5)));
        var error = await Assert.ThrowsAsync<FeeValidationException>(() => _world.FeeTypeService().UpdateAsync(
            1, new FeeTypeCommand("", FeeKind.Periodic, FeePeriod.Monthly, 10m, null, 29, 5)));

        Assert.Contains(error.Violations, v => v.Code == FeeRuleCode.TypeNameRequired);
        Assert.Contains(error.Violations, v => v.Code == FeeRuleCode.TypeDueDayRange);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task ToggleAndDelete_FollowTheRules()
    {
        var used = _world.FeeTypes.AddType(1);
        var free = _world.FeeTypes.AddType(2);
        _world.Charge(5, feeTypeId: 1);
        var service = _world.FeeTypeService();

        await service.ToggleActiveAsync(1);
        await service.ToggleActiveAsync(99);
        var error = await Assert.ThrowsAsync<FeeValidationException>(() => service.DeleteAsync(1));
        await service.DeleteAsync(2);
        await service.DeleteAsync(99);

        Assert.False(used.IsActive);
        Assert.Equal(FeeRuleCode.TypeHasCharges, Assert.Single(error.Violations).Code);
        Assert.Same(free, Assert.Single(_world.FeeTypes.Removed));
        Assert.Contains(used, _world.FeeTypes.Types);
    }

    [Theory]
    [InlineData(FeeKind.Periodic, FeePeriod.Annual, true)]
    [InlineData(FeeKind.Extraordinary, FeePeriod.None, true)]
    [InlineData(FeeKind.Periodic, FeePeriod.Monthly, false)]
    public async Task Assign_OnlyActiveMonthlyTypes(FeeKind kind, FeePeriod period, bool active)
    {
        _world.FeeTypes.AddType(1, kind, period, active: active);

        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => _world.FeeTypeService().AssignToActiveMembersAsync(1));
        var unknown = await Assert.ThrowsAsync<FeeValidationException>(
            () => _world.FeeTypeService().AssignToActiveMembersAsync(9));

        Assert.Equal(FeeRuleCode.TypeNotMonthly, Assert.Single(error.Violations).Code);
        Assert.Equal(FeeRuleCode.TypeNotFound, Assert.Single(unknown.Violations).Code);
        Assert.Empty(_world.FakeRecurring.EnsureCalls);
    }

    [Fact]
    public async Task Assign_SetsTypeOnActiveRealMembersWithoutFeeAndGeneratesMonths()
    {
        _world.FeeTypes.AddType(1);
        var target = _world.Members.AddMember(1);
        var withFee = _world.Members.AddMember(2);
        withFee.RecurringFeeTypeId = 7;
        var system = _world.Members.AddMember(3, systemAccount: true);
        var former = _world.Members.AddMember(4, active: false);

        var result = await _world.FeeTypeService().AssignToActiveMembersAsync(1);

        Assert.Equal(new FeeTypeAssignResult(1, "Tipus inventat 1"), result);
        Assert.Equal(1, target.RecurringFeeTypeId);
        Assert.Equal(7, withFee.RecurringFeeTypeId);
        Assert.Null(system.RecurringFeeTypeId);
        Assert.Null(former.RecurringFeeTypeId);
        Assert.Equal([_world.Clock.Today], _world.FakeRecurring.EnsureCalls);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Reads_AreForwardedToTheQueryService()
    {
        await _world.FeeTypeService().ListAsync(showAll: true);
        await _world.FeeTypeService().GetAsync(4);

        Assert.Equal(["list:True", "get:4"], _world.FeeTypeQueries.Calls);
    }
}
