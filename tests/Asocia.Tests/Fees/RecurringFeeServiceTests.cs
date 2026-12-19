using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees;

// Generación automática de meses de cuota y elección del mes de un ingreso.
public sealed class RecurringFeeServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Meses desde el alta (mes de alta incluido) hasta el mes siguiente a
    // hoy, con vencimiento, importe y concepto neutro.
    [Fact]
    public async Task Ensure_CreatesMonths_FromJoined_ToNextMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 15));

        int created;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            created = await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        Assert.Equal(5, created);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var charges = await db.FeeCharges
                .Where(c => c.MemberId == memberId)
                .OrderBy(c => c.PeriodStart)
                .ToListAsync();
            Assert.Equal(
                ["2027-01", "2027-02", "2027-03", "2027-04", "2027-05"],
                charges.Select(c => c.Concept));
            Assert.All(charges, c => Assert.Equal(150, c.Amount));
            Assert.All(charges, c => Assert.Equal(new DateOnly(2027, 1, 1).AddMonths(charges.IndexOf(c)), c.PeriodStart));
            Assert.Equal(new DateOnly(2027, 1, 31), charges[0].PeriodEnd);
            Assert.Equal(new DateOnly(2027, 2, 28), charges[1].PeriodEnd);
            Assert.All(charges, c => Assert.Equal(10, c.DueDate.Day));
        }
    }

    // Cambiar el importe no toca los meses ya generados: solo los nuevos
    // usan el importe nuevo.
    [Fact]
    public async Task Ensure_AmountChange_KeepsOldMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId,
            joinedOn: new DateOnly(2027, 1, 10), customAmount: 120);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.RecurringFeeAmount = 130;
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 6, 15));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var byMonth = await db.FeeCharges
                .Where(c => c.MemberId == memberId)
                .ToDictionaryAsync(c => c.Concept!, c => c.Amount);
            Assert.Equal(120, byMonth["2027-04"]);
            Assert.Equal(130, byMonth["2027-06"]);
            Assert.Equal(130, byMonth["2027-07"]);
        }
    }

    // Todo pagado: el mes siguiente (se crea su cargo).
    [Fact]
    public async Task Suggest_AllPaid_CreatesNextMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        SuggestedMonth suggested;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            foreach (var id in await db.FeeCharges.Select(c => c.Id).ToListAsync())
            {
                await charges.RecordPaymentAsync(id, 150, new DateOnly(2027, 4, 1), PaymentMethod.Cash);
            }

            suggested = await service.SuggestMonthAsync(memberId, new DateOnly(2027, 4, 3));
        }

        Assert.Equal(new DateOnly(2027, 6, 1), suggested.PeriodStart);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.FeeCharges.AnyAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 6, 1)));
        }
    }

    private static async Task<int> SeedMonthlyAsync(
        IServiceProvider services, decimal amount, int earlyPaymentDays = 5)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = earlyPaymentDays;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> SeedMemberAsync(
        IServiceProvider services, int number, int feeTypeId, DateOnly joinedOn,
        decimal? customAmount = null, DateOnly? leftOn = null)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: $"soci{number}@example.org", number: number, joinedOn: joinedOn);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeTypeId;
        member.RecurringFeeAmount = customAmount;
        if (leftOn.HasValue)
        {
            member.LeftOn = leftOn.Value;
            member.LeaveReason = LeaveReason.Voluntary;
        }

        await db.SaveChangesAsync();
        return memberId;
    }
}
