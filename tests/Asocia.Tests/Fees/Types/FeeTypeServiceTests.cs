using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Types;

// Lecturas y acciones de los tipos de cuota (tarea 211). SQLite real y datos
// inventados.
public sealed class FeeTypeServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static IFeeTypeService Types(IServiceProvider services) =>
        services.GetRequiredService<IFeeTypeService>();

    [Fact]
    public async Task ListAsync_ShowsActiveOrAll_AndCountsMembersWithoutFee()
    {
        using var factory = CreateFactory();
        await SeedTypeAsync(factory.Services, name: "Cuota activa");
        await SeedTypeAsync(factory.Services, name: "Cuota antigua", isActive: false);
        var monthly = await SeedTypeAsync(
            factory.Services, name: "Cuota mensual", period: FeePeriod.Monthly);
        var withFee = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "con@example.org", number: 1);
        await SetRecurringTypeAsync(factory.Services, withFee, monthly);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "sin@example.org", number: 2);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baja@example.org", number: 3,
            leftOn: new DateOnly(2027, 1, 31));

        using var scope = factory.Services.CreateScope();
        var active = await Types(scope.ServiceProvider).ListAsync(showAll: false);
        Assert.Equal(
            new[] { "Cuota activa", "Cuota mensual" }, active.Items.Select(t => t.Name));
        Assert.Equal(1, active.ActiveMembersWithoutFee);

        var all = await Types(scope.ServiceProvider).ListAsync(showAll: true);
        Assert.Equal(3, all.Items.Count);
    }

    [Fact]
    public async Task GetAsync_ReturnsTheValuesOrNull()
    {
        using var factory = CreateFactory();
        var id = await SeedTypeAsync(
            factory.Services, name: "Cuota mensual", period: FeePeriod.Monthly);

        using var scope = factory.Services.CreateScope();
        var values = await Types(scope.ServiceProvider).GetAsync(id);

        Assert.NotNull(values);
        Assert.Equal("Cuota mensual", values.Name);
        Assert.Equal(FeePeriod.Monthly, values.Period);
        Assert.Equal(10, values.DueDay);
        Assert.Equal(5, values.EarlyPaymentDays);

        Assert.Null(await Types(scope.ServiceProvider).GetAsync(999_999));
    }

    [Fact]
    public async Task CreateAsync_ValidAnnual_SavesIt_AndResetsMonthlyFields()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var created = await Types(scope.ServiceProvider).CreateAsync(
            new FeeTypeCommand("Cuota anual", FeeKind.Periodic, FeePeriod.Annual, 60, null, 5, 3));

        Assert.True(created.IsActive);
        var stored = await FindAsync(factory.Services, created.Id);
        Assert.NotNull(stored);
        Assert.Equal(60, stored.DefaultAmount);
        Assert.Equal(10, stored.DueDay);
        Assert.Equal(5, stored.EarlyPaymentDays);
    }

    [Fact]
    public async Task CreateAsync_Monthly_KeepsDueDayAndEarlyPaymentDays()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var created = await Types(scope.ServiceProvider).CreateAsync(
            new FeeTypeCommand(
                " Cuota mensual ", FeeKind.Periodic, FeePeriod.Monthly, 150, "Nota", 5, 3));

        var stored = await FindAsync(factory.Services, created.Id);
        Assert.NotNull(stored);
        Assert.Equal("Cuota mensual", stored.Name);
        Assert.Equal("Nota", stored.Description);
        Assert.Equal(5, stored.DueDay);
        Assert.Equal(3, stored.EarlyPaymentDays);
    }

    [Fact]
    public async Task CreateAsync_Invalid_ThrowsTheCodes()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var types = Types(scope.ServiceProvider);

        var noName = await Assert.ThrowsAsync<FeeValidationException>(() => types.CreateAsync(
            new FeeTypeCommand(" ", FeeKind.Periodic, FeePeriod.Annual, 60, null, 10, 5)));
        Assert.Contains(noName.Violations, v => v.Code == FeeRuleCode.TypeNameRequired);

        var noPeriod = await Assert.ThrowsAsync<FeeValidationException>(() => types.CreateAsync(
            new FeeTypeCommand("Cuota", FeeKind.Periodic, FeePeriod.None, 60, null, 10, 5)));
        Assert.Contains(noPeriod.Violations, v => v.Code == FeeRuleCode.TypePeriodRequired);

        var periodNotNone = await Assert.ThrowsAsync<FeeValidationException>(() => types.CreateAsync(
            new FeeTypeCommand("Cuota", FeeKind.Entry, FeePeriod.Annual, 60, null, 10, 5)));
        Assert.Contains(periodNotNone.Violations, v => v.Code == FeeRuleCode.TypePeriodMustBeNone);

        var badAmount = await Assert.ThrowsAsync<FeeValidationException>(() => types.CreateAsync(
            new FeeTypeCommand("Cuota", FeeKind.Periodic, FeePeriod.Annual, 0.004m, null, 10, 5)));
        Assert.Contains(badAmount.Violations, v => v.Code == FeeRuleCode.TypeAmountTooManyDecimals);

        var badDueDay = await Assert.ThrowsAsync<FeeValidationException>(() => types.CreateAsync(
            new FeeTypeCommand("Cuota", FeeKind.Periodic, FeePeriod.Monthly, 60, null, 29, 5)));
        Assert.Contains(badDueDay.Violations, v => v.Code == FeeRuleCode.TypeDueDayRange);
    }

    [Fact]
    public async Task UpdateAsync_ChangesTheType_OrThrowsWhenMissing()
    {
        using var factory = CreateFactory();
        var id = await SeedTypeAsync(factory.Services, name: "Cuota anual");

        using var scope = factory.Services.CreateScope();
        await Types(scope.ServiceProvider).UpdateAsync(
            id, new FeeTypeCommand("Cuota anual 2027", FeeKind.Periodic, FeePeriod.Annual, 70, "Nueva", 10, 5));

        var stored = await FindAsync(factory.Services, id);
        Assert.NotNull(stored);
        Assert.Equal("Cuota anual 2027", stored.Name);
        Assert.Equal(70, stored.DefaultAmount);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Types(scope.ServiceProvider).UpdateAsync(
            999_999, new FeeTypeCommand("Otra", FeeKind.Periodic, FeePeriod.Annual, 70, null, 10, 5)));
    }

    [Fact]
    public async Task ToggleActiveAsync_FlipsTheFlag()
    {
        using var factory = CreateFactory();
        var id = await SeedTypeAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        await Types(scope.ServiceProvider).ToggleActiveAsync(id);
        Assert.False((await FindAsync(factory.Services, id))!.IsActive);

        await Types(scope.ServiceProvider).ToggleActiveAsync(id);
        Assert.True((await FindAsync(factory.Services, id))!.IsActive);

        // Un id que no existe no hace nada (como la página).
        await Types(scope.ServiceProvider).ToggleActiveAsync(999_999);
    }

    [Fact]
    public async Task DeleteAsync_WithCharges_ThrowsTypeHasCharges_WithoutCharges_RemovesIt()
    {
        using var factory = CreateFactory();
        var withCharge = await SeedTypeAsync(factory.Services, name: "Con cuotas");
        var withoutCharge = await SeedTypeAsync(factory.Services, name: "Sin cuotas");
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        await SeedChargeAsync(factory.Services, memberId, withCharge);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Types(scope.ServiceProvider).DeleteAsync(withCharge));
        Assert.Equal(FeeRuleCode.TypeHasCharges, error.Code);
        Assert.NotNull(await FindAsync(factory.Services, withCharge));

        await Types(scope.ServiceProvider).DeleteAsync(withoutCharge);
        Assert.Null(await FindAsync(factory.Services, withoutCharge));
    }

    [Fact]
    public async Task AssignToActiveMembersAsync_OnlyMembersWithoutFee_AndGeneratesTheirMonths()
    {
        using var factory = CreateFactory();
        var monthly = await SeedTypeAsync(
            factory.Services, name: "Cuota mensual", period: FeePeriod.Monthly, amount: 20);
        var other = await SeedTypeAsync(
            factory.Services, name: "Otra mensual", period: FeePeriod.Monthly, amount: 30);
        var already = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "con@example.org", number: 1,
            joinedOn: new DateOnly(2027, 1, 10));
        await SetRecurringTypeAsync(factory.Services, already, other);
        var without = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "sin@example.org", number: 2,
            joinedOn: new DateOnly(2027, 1, 10));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baja@example.org", number: 3,
            joinedOn: new DateOnly(2026, 1, 1), leftOn: new DateOnly(2027, 1, 31));

        using var scope = factory.Services.CreateScope();
        var result = await Types(scope.ServiceProvider).AssignToActiveMembersAsync(monthly);

        Assert.Equal(1, result.Assigned);
        Assert.Equal("Cuota mensual", result.FeeTypeName);

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(monthly, (await db.Members.FindAsync(without))!.RecurringFeeTypeId);
        Assert.Equal(other, (await db.Members.FindAsync(already))!.RecurringFeeTypeId);
        // Del alta (enero) al mes siguiente a hoy (abril): enero a mayo.
        Assert.Equal(5, await db.FeeCharges.CountAsync(c => c.MemberId == without));
    }

    [Fact]
    public async Task AssignToActiveMembersAsync_NonMonthlyType_ThrowsTypeNotMonthly()
    {
        using var factory = CreateFactory();
        var annual = await SeedTypeAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Types(scope.ServiceProvider).AssignToActiveMembersAsync(annual));
        Assert.Equal(FeeRuleCode.TypeNotMonthly, error.Code);
    }

    private static async Task<int> SeedTypeAsync(
        IServiceProvider services,
        string name = "Cuota anual",
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Annual,
        decimal amount = 60,
        bool isActive = true)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var type = TestData.FeeType(
            name: name, kind: kind, period: period, defaultAmount: amount, isActive: isActive);
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private static async Task SetRecurringTypeAsync(
        IServiceProvider services, int memberId, int feeTypeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        (await db.Members.FindAsync(memberId))!.RecurringFeeTypeId = feeTypeId;
        await db.SaveChangesAsync();
    }

    private static async Task SeedChargeAsync(
        IServiceProvider services, int memberId, int feeTypeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.FeeCharges.Add(TestData.FeeCharge(memberId, feeTypeId));
        await db.SaveChangesAsync();
    }

    private static async Task<FeeType?> FindAsync(IServiceProvider services, int id)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    }
}
