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
    public async Task CreateAsync_PeriodicType_ThrowsFeeTypeMustNotBePeriodic()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CreateAsync(
                new FeeChargeCreateCommand(
                    memberId, typeId, 60, new DateOnly(2027, 5, 1), "Cuota anual")));

        Assert.Equal(FeeRuleCode.FeeTypeMustNotBePeriodic, error.Code);
        Assert.Equal(nameof(FeeChargeCreateCommand.FeeTypeId), error.Violations[0].Field);
    }

    [Fact]
    public async Task CreateAsync_SystemAccount_ThrowsMemberSystemAccount()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);
        var accountId = await SeedSystemAccountAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CreateAsync(
                new FeeChargeCreateCommand(
                    accountId, typeId, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso")));

        Assert.Equal(FeeRuleCode.MemberSystemAccount, error.Code);
    }

    [Fact]
    public async Task CreateAsync_MissingMemberOrType_ThrowsItsCode()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);

        using var scope = factory.Services.CreateScope();
        var noMember = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CreateAsync(
                new FeeChargeCreateCommand(
                    999_999, typeId, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso")));
        Assert.Equal(FeeRuleCode.MemberNotFound, noMember.Code);

        var noType = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CreateAsync(
                new FeeChargeCreateCommand(
                    memberId, 999_999, 30, new DateOnly(2027, 5, 1), "Cuota de ingreso")));
        Assert.Equal(FeeRuleCode.FeeTypeNotFound, noType.Code);
    }

    [Fact]
    public async Task CreateAsync_EmptyConcept_ThrowsConceptRequired()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).CreateAsync(
                new FeeChargeCreateCommand(
                    memberId, typeId, 30, new DateOnly(2027, 5, 1), "  ")));

        Assert.Equal(FeeRuleCode.ConceptRequired, error.Code);
    }

    [Fact]
    public async Task GenerateAsync_NonPeriodicOrMissingType_ThrowsItsCode()
    {
        using var factory = CreateFactory();
        var entry = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);

        using var scope = factory.Services.CreateScope();
        var notPeriodic = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).GenerateAsync(
                new FeeChargeGenerateCommand(
                    entry,
                    new DateOnly(2027, 1, 1),
                    new DateOnly(2027, 12, 31),
                    new DateOnly(2027, 3, 31),
                    30,
                    "Cuota de ingreso")));
        Assert.Equal(FeeRuleCode.FeeTypeMustBePeriodic, notPeriodic.Code);

        var missing = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).GenerateAsync(
                new FeeChargeGenerateCommand(
                    999_999,
                    new DateOnly(2027, 1, 1),
                    new DateOnly(2027, 12, 31),
                    new DateOnly(2027, 3, 31),
                    60,
                    "Cuota anual 2027")));
        Assert.Equal(FeeRuleCode.FeeTypeNotFound, missing.Code);
    }

    [Fact]
    public async Task GenerateAsync_EndBeforeStart_ThrowsPeriodEndBeforeStart()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).GenerateAsync(
                new FeeChargeGenerateCommand(
                    typeId,
                    new DateOnly(2027, 12, 31),
                    new DateOnly(2027, 1, 1),
                    new DateOnly(2027, 3, 31),
                    60,
                    "Cuota anual 2027")));

        Assert.Equal(FeeRuleCode.PeriodEndBeforeStart, error.Code);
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
    public async Task RecordPaymentAsync_NotesTooLong_ThrowsNotesTooLong()
    {
        using var factory = CreateFactory();
        var chargeId = await SeedChargeAsync(factory.Services, amount: 60);

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<FeeValidationException>(
            () => Charges(scope.ServiceProvider).RecordPaymentAsync(
                new FeePaymentCommand(
                    chargeId, 20, new DateOnly(2027, 2, 1), PaymentMethod.Cash,
                    Notes: new string('x', 501))));

        Assert.Equal(FeeRuleCode.NotesTooLong, error.Code);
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

    private static async Task<int> SeedSystemAccountAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: "tecnica@example.org");
        member.IsSystemAccount = true;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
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
