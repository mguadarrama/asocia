using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees;

// Invariantes de los meses de cuota mensual: un solo cargo por mes aunque
// cambie el tipo, la baja anula los meses posteriores sin pagos y el
// reingreso rehabilita los que anuló la baja (nunca los anulados a mano).
public sealed class MonthlyChargeInvariantTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Enero y febrero creados con el tipo A. Enero pagado. En febrero se
    // cambia al tipo B: enero y febrero se quedan como estaban (tipo A) y
    // marzo se crea con el tipo B. Nunca hay dos cargos del mismo mes.
    [Fact]
    public async Task ChangingMonthlyType_DoesNotDuplicateExistingMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var typeA = await SeedMonthlyTypeAsync(factory.Services, "Cuota A", 150);
        var typeB = await SeedMonthlyTypeAsync(factory.Services, "Cuota B", 180);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, typeA, joinedOn: new DateOnly(2027, 1, 10));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 1, 20));
            var january = await ChargeIdAsync(scope.ServiceProvider, memberId, new DateOnly(2027, 1, 1));
            await charges.RecordPaymentAsync(january, 150, new DateOnly(2027, 1, 20), PaymentMethod.Cash);
        }

        await SetMonthlyTypeAsync(factory.Services, memberId, typeB);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 2, 10));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var january = await db.FeeCharges
                .Include(c => c.Payments)
                .Where(c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 1, 1))
                .ToListAsync();
            var february = await db.FeeCharges
                .Where(c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 2, 1))
                .ToListAsync();
            var march = await db.FeeCharges
                .Where(c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 3, 1))
                .ToListAsync();

            Assert.Single(january);
            Assert.Equal(typeA, january[0].FeeTypeId);
            Assert.Equal(150, january[0].Payments.Sum(p => p.Amount));
            Assert.Single(february);
            Assert.Equal(typeA, february[0].FeeTypeId);
            Assert.Single(march);
            Assert.Equal(typeB, march[0].FeeTypeId);
        }
    }

    // Al pedir un mes que ya existe con otro tipo se devuelve el cargo que
    // hay, sin crear otro.
    [Fact]
    public async Task EnsureMonthCharge_ExistingMonthOfAnotherType_ReturnsExisting()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var typeA = await SeedMonthlyTypeAsync(factory.Services, "Cuota A", 150);
        var typeB = await SeedMonthlyTypeAsync(factory.Services, "Cuota B", 180);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, typeA, joinedOn: new DateOnly(2027, 1, 10));

        int existingId;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 1, 20));
            existingId = await ChargeIdAsync(scope.ServiceProvider, memberId, new DateOnly(2027, 1, 1));
        }

        await SetMonthlyTypeAsync(factory.Services, memberId, typeB);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charge = await service.EnsureMonthChargeAsync(memberId, new DateOnly(2027, 1, 15));

            Assert.Equal(existingId, charge.Id);
            Assert.Equal(typeA, charge.FeeTypeId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                1,
                await db.FeeCharges.CountAsync(
                    c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 1, 1)));
        }
    }

    // La baja anula los meses posteriores a la fecha de baja que no tienen
    // pagos; los que ya tienen dinero encima se quedan como están.
    [Fact]
    public async Task Leave_CancelsLaterMonthsWithoutPayments_AndKeepsPaidOnes()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            var april = await ChargeIdAsync(scope.ServiceProvider, memberId, new DateOnly(2027, 4, 1));
            await charges.RecordPaymentAsync(april, 150, new DateOnly(2027, 4, 2), PaymentMethod.Cash);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var error = await registry.LeaveAsync(
                memberId, new DateOnly(2027, 3, 15), LeaveReason.Voluntary);
            Assert.Null(error);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var byMonth = await db.FeeCharges
                .Where(c => c.MemberId == memberId)
                .ToDictionaryAsync(c => c.PeriodStart!.Value);

            Assert.Null(byMonth[new DateOnly(2027, 1, 1)].CancelledAtUtc);
            Assert.Null(byMonth[new DateOnly(2027, 2, 1)].CancelledAtUtc);
            Assert.Null(byMonth[new DateOnly(2027, 3, 1)].CancelledAtUtc);
            Assert.Null(byMonth[new DateOnly(2027, 4, 1)].CancelledAtUtc);
            Assert.NotNull(byMonth[new DateOnly(2027, 5, 1)].CancelledAtUtc);
            Assert.Equal(
                FeeCancelReasons.AfterLeave,
                byMonth[new DateOnly(2027, 5, 1)].CancelReason);
        }
    }

    // Asegurar un mes posterior a la baja se rechaza y no crea nada.
    [Fact]
    public async Task EnsureMonthCharge_AfterLeave_IsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1,
            roles: AppRole.Treasurer);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.LeftOn = new DateOnly(2027, 3, 15);
            member.LeaveReason = LeaveReason.Voluntary;
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await Assert.ThrowsAsync<FeeChargeOutsideMembershipException>(
                () => service.EnsureMonthChargeAsync(memberId, new DateOnly(2027, 4, 1)));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 4, 1)));
        }
    }

    // Abril y mayo quedaron anulados por la baja. Al reingresar en abril,
    // los dos vuelven a estar activos.
    [Fact]
    public async Task Rejoin_ReactivatesMonthsCancelledByLeave()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            await registry.LeaveAsync(memberId, new DateOnly(2027, 3, 15), LeaveReason.Voluntary);
            await registry.RejoinAsync(memberId, new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var april = await db.FeeCharges.SingleAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 4, 1));
            var may = await db.FeeCharges.SingleAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 5, 1));

            Assert.Null(april.CancelledAtUtc);
            Assert.Null(may.CancelledAtUtc);
        }
    }

    // Retrasar la baja más tarde también devuelve a la vida los meses que
    // vuelven a estar dentro del periodo de alta.
    [Fact]
    public async Task UpdateLeave_Later_ReactivatesMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            await registry.LeaveAsync(memberId, new DateOnly(2027, 2, 10), LeaveReason.Voluntary);
            await registry.UpdateLeaveAsync(memberId, new DateOnly(2027, 4, 20), LeaveReason.Voluntary);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var cancelled = await db.FeeCharges
                .Where(c => c.MemberId == memberId
                    && c.PeriodStart >= new DateOnly(2027, 3, 1)
                    && c.PeriodStart <= new DateOnly(2027, 4, 1))
                .ToListAsync();

            Assert.Equal(2, cancelled.Count);
            Assert.All(cancelled, c => Assert.Null(c.CancelledAtUtc));
        }
    }

    // Una cuota anulada a mano no vuelve con el reingreso.
    [Fact]
    public async Task Rejoin_DoesNotReactivateManuallyCancelledMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        int aprilId;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            aprilId = await ChargeIdAsync(scope.ServiceProvider, memberId, new DateOnly(2027, 4, 1));
            await charges.CancelAsync(aprilId, "Anulada a mano");
        }

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            await registry.LeaveAsync(memberId, new DateOnly(2027, 3, 15), LeaveReason.Voluntary);
            await registry.RejoinAsync(memberId, new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var april = await db.FeeCharges.FindAsync(aprilId);
            Assert.NotNull(april!.CancelledAtUtc);
            Assert.Equal("Anulada a mano", april.CancelReason);
        }
    }

    // La página de baja avisa de cuántos meses posteriores sin pagos se
    // anularán.
    [Fact]
    public async Task LeavePage_WarnsAboutCancelledMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1,
            roles: AppRole.Secretary);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, "Cuota mensual", 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        var html = await MembersTestHelper.GetStringAsync(
            client, secretaryId, $"/Members/Leave/{memberId}");

        // Hoy es el 1 de abril: solo mayo queda por delante y sin pagos.
        Assert.Contains("se anularán 1", html, StringComparison.Ordinal);
    }

    private static async Task<int> SeedMonthlyTypeAsync(
        IServiceProvider services, string name, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: name, kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 5;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> SeedMemberAsync(
        IServiceProvider services, int number, int feeTypeId, DateOnly joinedOn)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: $"soci{number}@example.org", number: number, joinedOn: joinedOn);
        await SetMonthlyTypeAsync(services, memberId, feeTypeId);
        return memberId;
    }

    private static async Task SetMonthlyTypeAsync(IServiceProvider services, int memberId, int feeTypeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeTypeId;
        await db.SaveChangesAsync();
    }

    private static async Task<int> ChargeIdAsync(
        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges
            .Where(c => c.MemberId == memberId && c.PeriodStart == periodStart)
            .Select(c => c.Id)
            .SingleAsync();
    }
}
