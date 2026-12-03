using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Pages;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Services;

// IReconciliationReviewService con SQLite real: la foto de Revisar ingresos
// (sugerencias, meses, buscador) y la confirmación con sus códigos de error.
// Datos inventados.
public sealed class ReconciliationReviewServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task<int> SeedMonthlyMemberAsync(
        IServiceProvider services,
        int number,
        DateOnly joinedOn,
        decimal amount,
        string firstName = "Marta",
        string lastName = "Puig Soler",
        string? email = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 5;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: email ?? $"soci{number}@example.org", number: number,
            firstName: firstName, lastName: lastName, joinedOn: joinedOn);

        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeType.Id;
        await db.SaveChangesAsync();
        return memberId;
    }

    // Un mes ya existente, para los tests que confirman un pago y esperan que
    // otro mes siga pendiente sin depender de que el GET lo genere.
    private static async Task SeedMonthlyChargeAsync(
        IServiceProvider services, int memberId, DateOnly periodStart, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.FindAsync(memberId);
        db.FeeCharges.Add(new FeeCharge
        {
            MemberId = memberId,
            FeeTypeId = member!.RecurringFeeTypeId!.Value,
            Concept = RecurringFeeCalendar.ToConcept(periodStart),
            PeriodStart = periodStart,
            PeriodEnd = periodStart.AddMonths(1).AddDays(-1),
            Amount = amount,
            DueDate = new DateOnly(periodStart.Year, periodStart.Month, 10),
            CreatedAtUtc = DateTime.UtcNow,
            IsRecurring = true,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<FeeChargeStatus?> ChargeStatusAsync(        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleOrDefaultAsync(c => c.MemberId == memberId && c.PeriodStart == periodStart);
        return charge is null
            ? null
            : FeeChargeStatusCalculator.Compute(charge, charge.Payments, new DateOnly(2027, 4, 1)).Status;
    }

    private static async Task<BankTransaction> LoadTransactionAsync(
        IServiceProvider services, int transactionId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.AsNoTracking().SingleAsync(t => t.Id == transactionId);
    }

    private static async Task MarkMatchedAsync(IServiceProvider services, int transactionId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var transaction = await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
        transaction.Status = BankTransactionStatus.Matched;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task LoadAsync_ReturnsPendingIncomes_WithTheMonthlySuggestion()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var page = await review.LoadAsync(accountId, 1);

        Assert.NotNull(page);
        Assert.Equal(accountId, page.AccountId);
        Assert.Single(page.Accounts);
        Assert.Equal(1, page.TotalPending);
        Assert.Equal(1, page.ConfirmableCount);
        Assert.Equal(1, page.PageNumber);

        var row = Assert.Single(page.Rows);
        Assert.Equal("MARTA PUIG SOLER", row.Transaction.Details);
        Assert.False(row.Ambiguous);

        var suggestion = Assert.Single(row.Suggestions);
        Assert.Equal(martaId, suggestion.MemberId);
        Assert.Equal("Marta Puig Soler", suggestion.MemberName);
        Assert.True(suggestion.HasMonthlyFee);
        Assert.Equal(new DateOnly(2027, 2, 1), suggestion.SuggestedMonth);
        Assert.True(suggestion.Score >= ReconcileRules.DefaultMinScore);
        Assert.Equal(SuggestionConfidence.High, suggestion.Confidence);
        Assert.Contains(suggestion.MonthChoices, m => m.PeriodStart == new DateOnly(2027, 2, 1) && m.Suggested);
    }

    // Leer Revisar ingresos no escribe: los meses que falten salen como
    // cuota virtual y se crean al confirmar.
    [Fact]
    public async Task LoadAsync_DoesNotCreateTheMissingMonthlyCharges()
    {
        using var factory = CreateFactory();
        await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var page = await review.LoadAsync(accountId, 1);

        Assert.NotNull(page);
        var suggestion = Assert.Single(Assert.Single(page.Rows).Suggestions);
        Assert.Equal(new DateOnly(2027, 2, 1), suggestion.SuggestedMonth);

        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await db.FeeCharges.CountAsync());
    }

    [Fact]
    public async Task LoadAsync_WithoutAccounts_ReturnsNull()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        Assert.Null(await review.LoadAsync(null, 1));
    }

    [Fact]
    public async Task SearchMembersAsync_FindsTheMember_AndReportsTheTransaction()
    {
        using var factory = CreateFactory();
        await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSFER",
            details: "INGRES SENSE NOM", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var found = await review.SearchMembersAsync(accountId, 1, transactionId, "Marta");

        Assert.NotNull(found);
        Assert.True(found.TransactionOnPage);
        var member = Assert.Single(found.Members);
        Assert.Equal("Marta Puig Soler", member.MemberName);
        Assert.True(member.HasMonthlyFee);
        Assert.NotEmpty(member.MonthChoices);
        Assert.Equal(new DateOnly(2027, 2, 1), member.SuggestedMonth);
        Assert.Single(found.Page.Rows);

        var empty = await review.SearchMembersAsync(accountId, 1, transactionId, "Ningu");
        Assert.NotNull(empty);
        Assert.Empty(empty.Members);
    }

    [Fact]
    public async Task SearchMembersAsync_TransactionOnAnotherPage_ReportsItIsNotOnThePage()
    {
        using var factory = CreateFactory();
        await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        for (var i = 0; i < 30; i++)
        {
            await BankingPagesHelper.SeedTransactionAsync(
                factory.Services, accountId, 10m, movement: "TRANSFER",
                details: $"QUOTA {i:00}", bookingDate: new DateOnly(2027, 1, 1).AddDays(i));
        }

        var firstTransactionId = await FirstTransactionIdAsync(factory.Services, accountId);

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var found = await review.SearchMembersAsync(accountId, 2, firstTransactionId, "Marta");

        Assert.NotNull(found);
        Assert.False(found.TransactionOnPage);
    }

    [Fact]
    public async Task ConfirmAsync_DefaultMonth_PaysTheSuggestedMonth_AndMarksTheTransactionMatched()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        // Enero ya existía; febrero lo crea la confirmación al pagarlo.
        await SeedMonthlyChargeAsync(
            factory.Services, martaId, new DateOnly(2027, 1, 1), 150m);
        await review.LoadAsync(accountId, 1);
        await review.ConfirmAsync(new ReconcileConfirmCommand(
            transactionId, martaId, [], ChosenMonth: null, [], LearnAlias: true,
            AllowOverpayment: false, ReviewerMemberId: martaId));

        Assert.Equal(
            FeeChargeStatus.Paid,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));

        var transaction = await LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
        Assert.Equal(martaId, transaction.ReviewedByMemberId);

        var done = await review.GetDoneAsync(transactionId);
        Assert.NotNull(done);
        Assert.Equal(BankTransactionStatus.Matched, done.Status);
        Assert.Equal("Marta Puig Soler", done.MemberName);
        Assert.Contains("2027-02", done.Concepts);
    }

    [Fact]
    public async Task ConfirmAsync_ChosenMonth_PaysThatMonth()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
        // Febrero ya existía: pagar enero no puede tocarlo.
        await SeedMonthlyChargeAsync(
            factory.Services, martaId, new DateOnly(2027, 2, 1), 150m);
        await review.LoadAsync(accountId, 1);

        await review.ConfirmAsync(new ReconcileConfirmCommand(
            transactionId, martaId, [], new DateOnly(2027, 1, 1), [], LearnAlias: false,
            AllowOverpayment: false, ReviewerMemberId: martaId));

        Assert.Equal(
            FeeChargeStatus.Paid,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
        Assert.Equal(
            FeeChargeStatus.Pending,
            await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
    }

    [Fact]
    public async Task ConfirmAsync_MemberWithoutMonthlyFeeAndNoCharges_ThrowsNoChargesGiven()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 7, firstName: "Pep", lastName: "Vidal");
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 30m, movement: "TRANSFER", details: "DONATIU");

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var error = await Assert.ThrowsAsync<ReconciliationException>(
            () => review.ConfirmAsync(new ReconcileConfirmCommand(
                transactionId, memberId, [], null, [], LearnAlias: false,
                AllowOverpayment: false, ReviewerMemberId: memberId)));
        Assert.Equal(ReconciliationErrorCode.NoChargesGiven, error.Code);
    }

    [Fact]
    public async Task ConfirmAsync_UnknownTransaction_ThrowsTransactionNotFound()
    {
        using var factory = CreateFactory();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 7);
        await BankingPagesHelper.SeedAccountAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        var error = await Assert.ThrowsAsync<ReconciliationException>(
            () => review.ConfirmAsync(new ReconcileConfirmCommand(
                999, memberId, [], null, [], LearnAlias: false,
                AllowOverpayment: false, ReviewerMemberId: memberId)));
        Assert.Equal(ReconciliationErrorCode.TransactionNotFound, error.Code);
    }

    [Fact]
    public async Task ConfirmAsync_AlreadyReviewed_ThrowsTransactionAlreadyReviewed()
    {
        using var factory = CreateFactory();
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 150m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();
        await review.LoadAsync(accountId, 1);
        await MarkMatchedAsync(factory.Services, transactionId);

        var error = await Assert.ThrowsAsync<ReconciliationException>(
            () => review.ConfirmAsync(new ReconcileConfirmCommand(
                transactionId, martaId, [], null, [], LearnAlias: false,
                AllowOverpayment: false, ReviewerMemberId: martaId)));
        Assert.Equal(ReconciliationErrorCode.TransactionAlreadyReviewed, error.Code);
    }

    [Fact]
    public async Task GetDoneAsync_UnknownTransaction_ReturnsNull()
    {
        using var factory = CreateFactory();
        await BankingPagesHelper.SeedAccountAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        Assert.Null(await review.GetDoneAsync(999));
    }

    private static async Task<int> FirstTransactionIdAsync(IServiceProvider services, int accountId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions
            .Where(t => t.BankAccountId == accountId)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .Select(t => t.Id)
            .FirstAsync();
    }
}
