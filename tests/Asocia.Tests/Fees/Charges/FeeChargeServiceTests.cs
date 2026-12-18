using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

public sealed class FeeChargeServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Criterio 1: 3 activos y 1 de baja -> 3 deudas; repetir -> 0 y 3 ya la tenian.
    [Fact]
    public async Task Generate_CreatesOneChargePerActiveMember_AndIsIdempotent()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var start = new DateOnly(2027, 1, 1);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        await MembersTestHelper.SeedMemberAsync(factory.Services, email: "socia1@example.org", number: 1, joinedOn: start);
        await MembersTestHelper.SeedMemberAsync(factory.Services, email: "socia2@example.org", number: 2, joinedOn: start);
        await MembersTestHelper.SeedMemberAsync(factory.Services, email: "socia3@example.org", number: 3, joinedOn: start);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baja@example.org", number: 4,
            joinedOn: new DateOnly(2026, 1, 1), leftOn: new DateOnly(2026, 6, 30));

        var first = await GenerateAsync(factory.Services, feeTypeId, start);
        Assert.Equal(3, first.Created);
        Assert.Equal(0, first.AlreadyExisted);

        var second = await GenerateAsync(factory.Services, feeTypeId, start);
        Assert.Equal(0, second.Created);
        Assert.Equal(3, second.AlreadyExisted);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(3, await db.FeeCharges.CountAsync());
    }

    // Criterio 2: alta el 1 de julio -> sin deuda del primer trimestre,
    // pero si del tercero.
    [Fact]
    public async Task Generate_MemberJoinedMidYear_MissesEarlierPeriods()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var quarterlyId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota trimestral", period: FeePeriod.Quarterly);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "enero@example.org", number: 1, joinedOn: new DateOnly(2026, 12, 5));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "julio@example.org", number: 2, joinedOn: new DateOnly(2027, 7, 1));

        var q1 = await GenerateAsync(factory.Services, quarterlyId, new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31));
        Assert.Equal(1, q1.Created);

        var q3 = await GenerateAsync(factory.Services, quarterlyId, new DateOnly(2027, 7, 1), new DateOnly(2027, 9, 30));
        Assert.Equal(2, q3.Created);
    }

    // Criterio 3: parcial de 20 sobre 60 -> parcial con 40 pendientes; +40 -> pagada.
    [Fact]
    public async Task RecordPayment_PartialThenFull_ChangesStatus()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.RecordPaymentAsync(chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.Cash);
        }

        var mid = await LoadStateAsync(factory.Services, chargeId, new DateOnly(2027, 4, 1));
        Assert.Equal(FeeChargeStatus.PartiallyPaid, mid.Status);
        Assert.Equal(40, mid.PendingAmount);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.RecordPaymentAsync(chargeId, 40, new DateOnly(2027, 3, 1), PaymentMethod.BankTransfer);
        }

        var end = await LoadStateAsync(factory.Services, chargeId, new DateOnly(2027, 4, 1));
        Assert.Equal(FeeChargeStatus.Paid, end.Status);
        Assert.Equal(0, end.PendingAmount);
    }

    // Criterio 4: pagar de mas se rechaza sin permiso explicito.
    [Fact]
    public async Task RecordPayment_Overpays_ThrowsUnlessAllowed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var ex = await Assert.ThrowsAsync<FeeOverpaymentException>(() =>
                service.RecordPaymentAsync(chargeId, 61, new DateOnly(2027, 2, 1), PaymentMethod.Cash));
            Assert.Equal(61, ex.Attempted);
            Assert.Equal(60, ex.Pending);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.RecordPaymentAsync(
                chargeId, 61, new DateOnly(2027, 2, 1), PaymentMethod.Cash, allowOverpayment: true);
        }

        var state = await LoadStateAsync(factory.Services, chargeId, new DateOnly(2027, 4, 1));
        Assert.Equal(FeeChargeStatus.Paid, state.Status);
    }

    [Fact]
    public async Task Cancel_MarksCharge_AndRejectsPayments()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.CancelAsync(chargeId, "Error al generar");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.CancelAsync(chargeId, "Otra vez"));
        }

        var state = await LoadStateAsync(factory.Services, chargeId, new DateOnly(2027, 4, 1));
        Assert.Equal(FeeChargeStatus.Cancelled, state.Status);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.RecordPaymentAsync(chargeId, 10, new DateOnly(2027, 2, 1), PaymentMethod.Cash));
        }
    }

    [Fact]
    public async Task RemovePayment_RestoresPending()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        int paymentId;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var payment = await service.RecordPaymentAsync(
                chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.Cash);
            paymentId = payment.Id;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.RemovePaymentAsync(paymentId);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RemovePaymentAsync(paymentId));
        }

        var state = await LoadStateAsync(factory.Services, chargeId, new DateOnly(2027, 4, 1));
        Assert.Equal(FeeChargeStatus.Pending, state.Status);
        Assert.Equal(60, state.PendingAmount);
    }

    [Fact]
    public async Task RemovePayment_WhenCashEntry_ThrowsDomainException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        int paymentId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var service = Resolve(scope.ServiceProvider);
            var payment = await service.RecordPaymentAsync(
                chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.Cash);
            paymentId = payment.Id;

            var cashAccount = new Asocia.Core.Ledger.CashAccount
            {
                Name = "Caja",
                OpeningBalance = 0,
                OpeningDate = new DateOnly(2027, 1, 1),
            };
            db.CashAccounts.Add(cashAccount);
            await db.SaveChangesAsync();
            db.CashEntries.Add(new Asocia.Core.Ledger.CashEntry
            {
                CashAccountId = cashAccount.Id,
                Date = new DateOnly(2027, 2, 1),
                Description = "Cuota 2027-02",
                Amount = 20,
                FeePaymentId = payment.Id,
                CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
            });
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var error = await Assert.ThrowsAsync<CashPaymentRemovalException>(() =>
                service.RemovePaymentAsync(paymentId));
            Assert.Equal(paymentId, error.PaymentId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.FeePayments.CountAsync());
            Assert.Equal(1, await db.CashEntries.CountAsync());
        }
    }

    [Fact]
    public async Task CreateSingle_CreatesChargeWithoutPeriod_ForEntryFee()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(factory.Services, email: "nueva@example.org", number: 7);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry, period: FeePeriod.None, amount: 30);

        FeeCharge charge;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            charge = await service.CreateSingleAsync(
                memberId, feeTypeId, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso");
        }

        Assert.Null(charge.PeriodStart);
        Assert.Equal("Cuota de ingreso", charge.Concept);

        // Dos extraordinarias iguales no chocan con el indice unico.
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.CreateSingleAsync(memberId, feeTypeId, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso");
        }
    }

    [Fact]
    public async Task RecordPayment_InsideCallerTransaction_WaitsForCallerCommit()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var service = Resolve(scope.ServiceProvider);

        await using var transaction = await db.Database.BeginTransactionAsync();
        await service.RecordPaymentAsync(chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.BankTransfer);
        Assert.Equal(1, await db.FeePayments.CountAsync());
        await transaction.RollbackAsync();

        using var check = factory.Services.CreateScope();
        var checkDb = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await checkDb.FeePayments.CountAsync());
    }

    // El caso de uso de Core con sus adaptadores EF del scope (tarea 273:
    // ya no se construye a mano con el DbContext).
    private static IFeeChargeService Resolve(IServiceProvider services) =>
        services.GetRequiredService<IFeeChargeService>();

    private static async Task<FeeChargeGenerationResult> GenerateAsync(
        IServiceProvider services, int feeTypeId, DateOnly periodStart, DateOnly? periodEnd = null)
    {
        using var scope = services.CreateScope();
        var service = Resolve(scope.ServiceProvider);
        return await service.GenerateForPeriodAsync(
            feeTypeId, periodStart, periodEnd ?? new DateOnly(2027, 12, 31),
            new DateOnly(2027, 3, 31), 60, "Cuota anual 2027");
    }

    private static async Task<int> SeedChargeAsync(IServiceProvider services, decimal amount)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(services, email: "deudora@example.org", number: 9);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(services, amount: amount);
        using var scope = services.CreateScope();
        var service = Resolve(scope.ServiceProvider);
        var charge = await service.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        return charge.Id;
    }

    private static async Task<FeeChargeState> LoadStateAsync(
        IServiceProvider services, int chargeId, DateOnly today)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.Id == chargeId);
        return FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);
    }
}
