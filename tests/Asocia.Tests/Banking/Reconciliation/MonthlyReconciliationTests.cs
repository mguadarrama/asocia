using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

// Confirmar ingresos contra cuotas mensuales: reparto de varios meses,
// atrasos, socio sin mensualidad con una deuda puntual, confirmación masiva
// con meses que compiten, cuota virtual, baja y reasignación de un ingreso a
// otro socio y otro mes. Datos inventados.
public sealed class MonthlyReconciliationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    // Un ingreso del doble de la cuota paga el mes sugerido y el siguiente,
    // comprobando el saldo pendiente de cada mes.
    [Fact]
    public async Task ConfirmAsync_DoubleAmount_PaysTwoMonthsFromTheOldestSuggestion()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 300m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 3, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var page = await review.LoadAsync(accountId, 1);
        Assert.NotNull(page);
        var suggestion = Assert.Single(Assert.Single(page.Rows).Suggestions);
        Assert.Equal(new DateOnly(2026, 12, 1), suggestion.SuggestedMonth);
        Assert.Equal(
            [new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1)],
            suggestion.CoveredMonths);

        await review.ConfirmAsync(new ReconcileConfirmCommand(
            transactionId, martaId, [], ChosenMonth: null, [], LearnAlias: false,
            AllowOverpayment: false, ReviewerMemberId: martaId));

        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2026, 12, 1)));
        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 1, 1)));
        Assert.Equal(150, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(150, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 3, 1)));

        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
    }

    // Varios meses de atraso: un ingreso de 800 € con cuota de 200 € y enero
    // ya pagado salda febrero a mayo; junio sigue pendiente.
    [Fact]
    public async Task ConfirmAsync_ArrearsCovered_StartsAtOldestPending_AndStopsAtAmount()
    {
        using var factory = CreateFactory();
        factory.Time.SetUtcNow(new DateTimeOffset(2027, 6, 3, 12, 0, 0, TimeSpan.Zero));
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2027, 1, 1), amount: 200);
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 6, 3));

        var januaryId = await ChargeIdAsync(factory.Services, martaId, new DateOnly(2027, 1, 1));
        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RecordPaymentAsync(
                januaryId, 200, new DateOnly(2027, 1, 10), PaymentMethod.Cash);
        }

        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 800m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 6, 3));

        using var scope2 = factory.Services.CreateScope();
        var review = scope2.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
        var page = await review.LoadAsync(accountId, 1);
        Assert.NotNull(page);
        var suggestion = Assert.Single(Assert.Single(page.Rows).Suggestions);
        Assert.Equal(new DateOnly(2027, 2, 1), suggestion.SuggestedMonth);
        Assert.Equal(
            [
                new DateOnly(2027, 2, 1),
                new DateOnly(2027, 3, 1),
                new DateOnly(2027, 4, 1),
                new DateOnly(2027, 5, 1),
            ],
            suggestion.CoveredMonths);

        await review.ConfirmAsync(new ReconcileConfirmCommand(
            transactionId, martaId, [], new DateOnly(2027, 2, 1), [], LearnAlias: false,
            AllowOverpayment: false, ReviewerMemberId: martaId));

        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 3, 1)));
        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 4, 1)));
        Assert.Equal(0, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 5, 1)));
        Assert.Equal(200, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 6, 1)));
    }

    // Un socio sin cuota mensual pero con una sola deuda puntual: el flujo de
    // Revisar ingresos la cobra indicando su id.
    [Fact]
    public async Task ConfirmAsync_MemberWithoutMonthlyFee_WithSingleCharge_ChargesIt()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 7,
            firstName: "Pep", lastName: "Vidal", joinedOn: new DateOnly(2027, 1, 10));
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de material", kind: FeeKind.Extraordinary,
            period: FeePeriod.None, amount: 60);
        var chargeId = await CreateSingleChargeAsync(
            factory.Services, memberId, feeTypeId, 60);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 60m, movement: "TRANSFER",
            details: "PEP VIDAL", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var page = await review.LoadAsync(accountId, 1);
        Assert.NotNull(page);
        var suggestion = Assert.Single(Assert.Single(page.Rows).Suggestions);
        Assert.Equal(memberId, suggestion.MemberId);
        Assert.False(suggestion.HasMonthlyFee);
        Assert.Equal(chargeId, Assert.Single(suggestion.Charges).ChargeId);

        await review.ConfirmAsync(new ReconcileConfirmCommand(
            transactionId, memberId, [chargeId], ChosenMonth: null, [], LearnAlias: false,
            AllowOverpayment: false, ReviewerMemberId: memberId));

        Assert.Equal(0, await PendingByChargeIdAsync(factory.Services, chargeId));
        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
        Assert.Equal(1, await CountPaymentsAsync(factory.Services, transactionId));
    }

    // La masiva usa el mes que propone SuggestMonth: el ingreso de abril paga
    // abril aunque enero y febrero sigan pendientes.
    [Fact]
    public async Task ConfirmAllAsync_CompetingMonths_PaysOnlyTheSuggestedMonth()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var marchId = await ChargeIdAsync(factory.Services, martaId, new DateOnly(2027, 3, 1));
        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RecordPaymentAsync(
                marchId, 150, new DateOnly(2027, 3, 5), PaymentMethod.Cash);
        }

        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 4, 3));

        ReconciliationBulkResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            result = await service.ConfirmAllAsync(accountId, ReconcileRules.DefaultMinScore, martaId);
        }

        Assert.Equal(1, result.Confirmed);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(
            FeeChargeStatus.Paid,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 4, 1)));
        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(150, await PendingAmountAsync(
            factory.Services, martaId, new DateOnly(2027, 1, 1)));

        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
    }

    // Confirmar un mes posterior a la baja se rechaza y no crea el cargo
    // virtual: la transacción de la confirmación se revierte entera.
    [Fact]
    public async Task ConfirmAsync_MonthAfterLeave_Throws_AndCreatesNoCharge()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150,
            leftOn: new DateOnly(2027, 3, 15));
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
            await Assert.ThrowsAsync<FeeChargeOutsideMembershipException>(
                () => review.ConfirmAsync(new ReconcileConfirmCommand(
                    transactionId, martaId, [], new DateOnly(2027, 4, 1), [], LearnAlias: false,
                    AllowOverpayment: false, ReviewerMemberId: martaId)));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == martaId && c.PeriodStart == new DateOnly(2027, 4, 1)));
        }

        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        Assert.Equal(0, await CountPaymentsAsync(factory.Services, transactionId));
    }

    // Si la confirmación falla por importe sobrante, el cargo virtual que se
    // acaba de crear para el mes elegido tampoco se queda.
    [Fact]
    public async Task ConfirmAsync_OverpaymentAfterVirtualCharge_RollsBackTheNewCharge()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 5000m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));
        var chosen = new DateOnly(2027, 8, 1);

        using (var scope = factory.Services.CreateScope())
        {
            var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
            await Assert.ThrowsAsync<FeeOverpaymentException>(
                () => review.ConfirmAsync(new ReconcileConfirmCommand(
                    transactionId, martaId, [], chosen, [], LearnAlias: false,
                    AllowOverpayment: false, ReviewerMemberId: martaId)));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == martaId && c.PeriodStart == chosen));
            Assert.Equal(0, await db.FeeCharges.CountAsync());
            Assert.Equal(0, await db.FeePayments.CountAsync());
        }

        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
    }

    // Reasignar un ingreso a otro socio y otro mes: tras deshacer, el pago
    // queda en la cuota del otro socio, no en la del primero.
    [Fact]
    public async Task ConfirmAsync_ReassignToAnotherMemberAndMonth_PersistsTheNewOwner()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150,
            firstName: "Marta", lastName: "Puig Soler", email: "marta@example.org");
        var laiaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 6, joinedOn: new DateOnly(2026, 12, 1), amount: 150,
            firstName: "Laia", lastName: "Font Casals", email: "laia@example.org");
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
            await review.ConfirmAsync(new ReconcileConfirmCommand(
                transactionId, martaId, [], ChosenMonth: null, [], LearnAlias: false,
                AllowOverpayment: false, ReviewerMemberId: martaId));
        }

        Assert.Equal(
            FeeChargeStatus.Paid,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            await service.UndoAsync(transactionId);
        }

        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));

        using (var scope = factory.Services.CreateScope())
        {
            var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
            await review.ConfirmAsync(new ReconcileConfirmCommand(
                transactionId, laiaId, [], new DateOnly(2027, 4, 1), [], LearnAlias: false,
                AllowOverpayment: false, ReviewerMemberId: martaId));

            var done = await review.GetDoneAsync(transactionId);
            Assert.NotNull(done);
            Assert.Equal(BankTransactionStatus.Matched, done.Status);
            Assert.Equal("Laia Font Casals", done.MemberName);
            Assert.Equal(["2027-04"], done.Concepts);
        }

        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(
            FeeChargeStatus.Paid,
            await ChargeStatusAsync(factory.Services, laiaId, new DateOnly(2027, 4, 1)));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var payments = await db.FeePayments
                .Include(p => p.FeeCharge)
                .Where(p => p.BankTransactionId == transactionId)
                .ToListAsync();
            var payment = Assert.Single(payments);
            Assert.Equal(laiaId, payment.FeeCharge!.MemberId);
            Assert.Equal(new DateOnly(2027, 4, 1), payment.FeeCharge.PeriodStart);
        }
    }

    // --- Ayudas locales -----------------------------------------------------

    private static async Task<int> SeedMonthlyMemberAsync(
        IServiceProvider services,
        int number,
        DateOnly joinedOn,
        decimal amount,
        string firstName = "Marta",
        string lastName = "Puig Soler",
        string? email = null,
        DateOnly? leftOn = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: $"Cuota mensual {number}", kind: FeeKind.Periodic,
            period: FeePeriod.Monthly, defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 5;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: email ?? $"soci{number}@example.org", number: number,
            firstName: firstName, lastName: lastName, joinedOn: joinedOn, leftOn: leftOn);

        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeType.Id;
        await db.SaveChangesAsync();
        return memberId;
    }

    private static async Task EnsureChargesAsync(IServiceProvider services, DateOnly today)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IRecurringFeeService>()
            .EnsureChargesAsync(today);
    }

    private static async Task<int> CreateSingleChargeAsync(
        IServiceProvider services, int memberId, int feeTypeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await service.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota de material");
        return charge.Id;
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

    private static async Task<FeeChargeStatus> ChargeStatusAsync(
        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.MemberId == memberId && c.PeriodStart == periodStart);
        return FeeChargeStatusCalculator.Compute(charge, charge.Payments, new DateOnly(2027, 4, 1)).Status;
    }

    private static async Task<decimal> PendingAmountAsync(
        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.MemberId == memberId && c.PeriodStart == periodStart);
        return charge.Amount - charge.Payments.Sum(p => p.Amount);
    }

    private static async Task<decimal> PendingByChargeIdAsync(
        IServiceProvider services, int chargeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Payments)
            .SingleAsync(c => c.Id == chargeId);
        return charge.Amount - charge.Payments.Sum(p => p.Amount);
    }

    private static async Task<BankTransaction> LoadTransactionAsync(
        IServiceProvider services, int transactionId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.AsNoTracking().SingleAsync(t => t.Id == transactionId);
    }

    private static async Task<int> CountPaymentsAsync(
        IServiceProvider services, int transactionId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments.CountAsync(p => p.BankTransactionId == transactionId);
    }
}
