using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

// Comandos nuevos de cuotas (tarea 211): reciben un record, aplican las
// reglas y devuelven codigos de error. SQLite real y datos inventados.
public sealed class FeeChargeCommandTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static IFeeChargeService Charges(IServiceProvider services) =>
        services.GetRequiredService<IFeeChargeService>();

    [Fact]
    public async Task CreateAsync_ValidCommand_CreatesEntryCharge()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "nueva@example.org", number: 1);
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);

        using var scope = factory.Services.CreateScope();
        var charge = await Charges(scope.ServiceProvider).CreateAsync(
            new FeeChargeCreateCommand(
                memberId, typeId, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso"));

        Assert.Equal(memberId, charge.MemberId);
        Assert.Null(charge.PeriodStart);
        Assert.Equal("Cuota de ingreso", charge.Concept);
    }

    [Fact]
    public async Task RecordPaymentAsync_Command_RecordsAndRejectsOverpayment()
    {
        using var factory = CreateFactory();
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using var scope = factory.Services.CreateScope();
        var payment = await Charges(scope.ServiceProvider).RecordPaymentAsync(
            new FeePaymentCommand(
                chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.Cash, Notes: "A mano"));

        Assert.Equal(20, payment.Amount);
        Assert.Equal("A mano", payment.Notes);

        await Assert.ThrowsAsync<FeeOverpaymentException>(
            () => Charges(scope.ServiceProvider).RecordPaymentAsync(
                new FeePaymentCommand(
                    chargeId, 100, new DateOnly(2027, 2, 2), PaymentMethod.Cash)));
    }

    [Fact]
    public async Task CancelAsync_Command_Cancels_AndEmptyReasonThrows()
    {
        using var factory = CreateFactory();
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CancelAsync(
                new FeeChargeCancelCommand(chargeId, " ")));
        Assert.Equal(FeeRuleCode.ReasonRequired, error.Code);

        await Charges(scope.ServiceProvider).CancelAsync(
            new FeeChargeCancelCommand(chargeId, "Generada por error"));

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges.FindAsync(chargeId);
        Assert.NotNull(charge);
        Assert.NotNull(charge.CancelledAtUtc);
        Assert.Equal("Generada por error", charge.CancelReason);
    }

    private static async Task<int> SeedChargeAsync(IServiceProvider services, decimal amount)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: "deudora@example.org", number: 9);
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(services, amount: amount);

        using var scope = services.CreateScope();
        var charge = await Charges(scope.ServiceProvider).CreateSingleAsync(
            memberId, typeId, amount, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        return charge.Id;
    }
}
