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

    // Con baja en febrero, no se generan meses posteriores a la baja.
    [Fact]
    public async Task Ensure_StopsAtLeftOn()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId,
            joinedOn: new DateOnly(2027, 1, 15), leftOn: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var concepts = await db.FeeCharges
                .OrderBy(c => c.PeriodStart)
                .Select(c => c.Concept)
                .ToListAsync();
            Assert.Equal(["2027-01", "2027-02"], concepts);
        }
    }

    // Importe propio frente al del tipo: los meses usan el del socio.
    [Fact]
    public async Task Ensure_CustomAmount_UsesMemberAmount()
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
            var amounts = await db.FeeCharges
                .Where(c => c.MemberId == memberId)
                .Select(c => c.Amount)
                .ToListAsync();
            Assert.NotEmpty(amounts);
            Assert.All(amounts, a => Assert.Equal(120, a));
        }
    }

    // Idempotencia: dos llamadas seguidas no duplican.
    [Fact]
    public async Task Ensure_Twice_DoesNotDuplicate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        int first;
        int second;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            first = await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            second = await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        Assert.Equal(5, first);
        Assert.Equal(0, second);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(5, await db.FeeCharges.CountAsync());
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

    // Pago del día 3: el mes del pago.
    [Fact]
    public async Task Suggest_DayThree_ChoosesThatMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        SuggestedMonth suggested;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            suggested = await service.SuggestMonthAsync(memberId, new DateOnly(2027, 4, 3));
        }

        Assert.Equal(new DateOnly(2027, 4, 1), suggested.PeriodStart);
        Assert.Equal(150, suggested.PendingAmount);
    }

    // Pago del día 29 con 5 días de adelanto: el mes siguiente.
    [Fact]
    public async Task Suggest_LateMarch_ChoosesApril()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150, earlyPaymentDays: 5);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        SuggestedMonth suggested;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            suggested = await service.SuggestMonthAsync(memberId, new DateOnly(2027, 3, 29));
        }

        Assert.Equal(new DateOnly(2027, 4, 1), suggested.PeriodStart);
    }

    // Mes objetivo ya pagado: el pendiente más antiguo.
    [Fact]
    public async Task Suggest_TargetPaid_ChoosesOldestPending()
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
            var april = await ChargeIdAsync(scope.ServiceProvider, memberId, new DateOnly(2027, 4, 1));
            await charges.RecordPaymentAsync(april, 150, new DateOnly(2027, 4, 2), PaymentMethod.Cash);
            suggested = await service.SuggestMonthAsync(memberId, new DateOnly(2027, 4, 3));
        }

        Assert.Equal(new DateOnly(2027, 1, 1), suggested.PeriodStart);
    }

    // Pago con dos meses de retraso: el mes del pago, si está pendiente.
    [Fact]
    public async Task Suggest_LatePayment_ChoosesPaymentMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        SuggestedMonth suggested;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            suggested = await service.SuggestMonthAsync(memberId, new DateOnly(2027, 3, 20));
        }

        Assert.Equal(new DateOnly(2027, 3, 1), suggested.PeriodStart);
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

    // Un ingreso de 300 € con cuota de 150 € cubre dos meses.
    [Fact]
    public async Task OrderCharges_ThreeHundred_CoversTwoMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var feeTypeId = await SeedMonthlyAsync(factory.Services, amount: 150);
        var memberId = await SeedMemberAsync(
            factory.Services, number: 5, feeTypeId: feeTypeId, joinedOn: new DateOnly(2027, 1, 10));

        IReadOnlyList<int> order;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await service.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            order = await service.OrderChargesForAmountAsync(memberId, new DateOnly(2027, 3, 1), 300);
        }

        Assert.Equal(2, order.Count);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var months = await db.FeeCharges
                .Where(c => order.Contains(c.Id))
                .OrderBy(c => c.PeriodStart)
                .Select(c => c.PeriodStart)
                .ToListAsync();
            Assert.Equal([new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1)], months);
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

    private static async Task<int> ChargeIdAsync(IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges
            .Where(c => c.MemberId == memberId && c.PeriodStart == periodStart)
            .Select(c => c.Id)
            .SingleAsync();
    }
}
