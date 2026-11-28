using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Servicio de clasificacion: reglas, cambios de estado y clasificacion en
// masa. Datos inventados.
[Collection("LedgerTests")]
public sealed class CategorizationServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // La normalizacion es la de la huella: mayusculas sin acentos y espacios
    // repetidos juntos. La regla aprendida reconoce el mismo texto escrito
    // de otra forma.
    [Fact]
    public async Task LearnAndSuggest_IgnoresCaseAccentsAndSpaces()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -45.20m, movement: "  Rebut   local ", details: " Asseguranca   Local ");

        await ClassifyAsync(factory.Services, transactionId, categoryId, RuleScope.MovementAndDetails, treasurerId);

        var rules = await LedgerTestHelper.LoadRulesAsync(factory.Services);
        var rule = Assert.Single(rules);
        Assert.Equal("REBUT LOCAL", rule.MovementKey);
        Assert.Equal("ASSEGURANCA LOCAL", rule.DetailsKey);
        Assert.Equal(treasurerId, rule.CreatedByMemberId);

        var secondId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -52m, movement: "rebut local", details: "asseguranca local");
        var second = await LedgerTestHelper.LoadTransactionAsync(factory.Services, secondId);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        var suggested = service.Suggest(second, rules);

        Assert.NotNull(suggested);
        Assert.Equal(categoryId, suggested.Id);
    }

    [Fact]
    public async Task Learn_None_MovementOnly_AndBoth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);

        var noneId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -10m, movement: "PAGAMENT", details: "CONCEPTE A");
        await ClassifyAsync(factory.Services, noneId, categoryId, RuleScope.None, treasurerId);
        Assert.Empty(await LedgerTestHelper.LoadRulesAsync(factory.Services));

        var movementId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -11m, movement: "PAGAMENT", details: "CONCEPTE B");
        await ClassifyAsync(factory.Services, movementId, categoryId, RuleScope.MovementOnly, treasurerId);

        var bothId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -12m, movement: "PAGAMENT", details: "CONCEPTE C");
        await ClassifyAsync(factory.Services, bothId, categoryId, RuleScope.MovementAndDetails, treasurerId);

        var rules = await LedgerTestHelper.LoadRulesAsync(factory.Services);
        Assert.Equal(2, rules.Count);
        Assert.Contains(rules, r => r.MovementKey == "PAGAMENT" && r.DetailsKey is null);
        Assert.Contains(rules, r => r.MovementKey == "PAGAMENT" && r.DetailsKey == "CONCEPTE C");
    }

    // Si la regla ya existia, aprender con otra categoria la cambia en vez
    // de crear un duplicado.
    [Fact]
    public async Task Learn_ExistingRule_ChangesCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var firstCategory = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Agua");
        var secondCategory = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Mantenimiento", sortOrder: 20);

        var firstId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -20m, movement: "REBUT", details: "FACTURA AIGUA");
        await ClassifyAsync(factory.Services, firstId, firstCategory, RuleScope.MovementAndDetails, treasurerId);

        var secondId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -22m, movement: "REBUT", details: "FACTURA AIGUA");
        await ClassifyAsync(factory.Services, secondId, secondCategory, RuleScope.MovementAndDetails, treasurerId);

        var rules = await LedgerTestHelper.LoadRulesAsync(factory.Services);
        var rule = Assert.Single(rules);
        Assert.Equal(secondCategory, rule.CategoryId);
    }

    [Fact]
    public async Task Classify_SetsCategoryStatusAndReviewer()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -30m);

        await ClassifyAsync(factory.Services, transactionId, categoryId, RuleScope.None, treasurerId);

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(treasurerId, transaction.ReviewedByMemberId);
        Assert.NotNull(transaction.ReviewedAtUtc);
    }

    [Fact]
    public async Task Unclassify_Expense_ReturnsToUnreviewed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -30m);
        await ClassifyAsync(factory.Services, transactionId, categoryId, RuleScope.None, treasurerId);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
            await service.UnclassifyAsync(transactionId);
        }

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        Assert.Null(transaction.CategoryId);
        Assert.Null(transaction.ReviewedByMemberId);
    }

    [Fact]
    public async Task Unclassify_Income_ReturnsToNotAFee()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, BankTransactionStatus.NotAFee, movement: "TRANSFER", details: "DONATIU");
        await ClassifyAsync(factory.Services, transactionId, categoryId, RuleScope.None, treasurerId);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
            await service.UnclassifyAsync(transactionId);
        }

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.NotAFee, transaction.Status);
        Assert.Null(transaction.CategoryId);
    }

    // Un ingreso sin revisar sigue en Revisar ingresos; uno ya emparejado no
    // se toca.
    [Theory]
    [InlineData(BankTransactionStatus.Unreviewed)]
    [InlineData(BankTransactionStatus.Matched)]
    public async Task Classify_IncomeInWrongStatus_Throws(BankTransactionStatus status)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, status, movement: "TRANSFER", details: "DONATIU");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        var ex = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ClassifyAsync(transactionId, categoryId, RuleScope.None, treasurerId));
        Assert.Equal(CategorizationErrorCode.TransactionNotClassifiable, ex.Code);
    }

    [Fact]
    public async Task Classify_InactiveCategory_Throws()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, isActive: false);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -30m);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        var ex = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ClassifyAsync(transactionId, categoryId, RuleScope.None, treasurerId));
        Assert.Equal(CategorizationErrorCode.CategoryInactive, ex.Code);
    }

    [Fact]
    public async Task Classify_WrongKind_Throws()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -30m);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        var ex = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ClassifyAsync(transactionId, categoryId, RuleScope.None, treasurerId));
        Assert.Equal(CategorizationErrorCode.CategoryKindMismatch, ex.Code);
    }

    // En Movimientos clasificados se puede cambiar la categoria de un
    // movimiento ya clasificado (sigue siendo «Categorized»).
    [Fact]
    public async Task Classify_AlreadyCategorized_ChangesCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var first = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var second = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Luz", sortOrder: 20);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -30m);

        await ClassifyAsync(factory.Services, transactionId, first, RuleScope.None, treasurerId);
        await ClassifyAsync(factory.Services, transactionId, second, RuleScope.None, treasurerId);

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(second, transaction.CategoryId);
    }

    [Fact]
    public async Task ApplySuggestions_ClassifiesAllPendingWithSuggestion()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var expenseCategory = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var incomeCategory = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income, sortOrder: 20);

        await SeedRuleAsync(factory.Services, expenseCategory, "REBUT", null);
        await SeedRuleAsync(factory.Services, incomeCategory, "TRANSFER", null);

        var first = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -10m, movement: "REBUT", details: "A");
        var second = await LedgerTestHelper.SeedTransactionAsync(factory.Services, -20m, movement: "REBUT", details: "B");
        var noSuggestion = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -30m, movement: "ALTRES", details: "C");
        var income = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, BankTransactionStatus.NotAFee, movement: "TRANSFER", details: "DONATIU");
        var incomeUnreviewed = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 30m, BankTransactionStatus.Unreviewed, movement: "TRANSFER", details: "DONATIU");

        int count;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
            count = await service.ApplySuggestionsAsync(treasurerId);
        }

        Assert.Equal(3, count);
        Assert.Equal(
            BankTransactionStatus.Categorized,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, first)).Status);
        Assert.Equal(
            BankTransactionStatus.Categorized,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, second)).Status);
        Assert.Equal(
            BankTransactionStatus.Unreviewed,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, noSuggestion)).Status);
        Assert.Equal(
            BankTransactionStatus.Categorized,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, income)).Status);
        Assert.Equal(
            BankTransactionStatus.Unreviewed,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, incomeUnreviewed)).Status);
    }

    private static async Task ClassifyAsync(
        IServiceProvider services,
        int transactionId,
        int categoryId,
        RuleScope learn,
        int reviewerId)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
        await service.ClassifyAsync(transactionId, categoryId, learn, reviewerId);
    }

    private static async Task SeedRuleAsync(
        IServiceProvider services,
        int categoryId,
        string movementKey,
        string? detailsKey)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.CategoryRules.Add(new CategoryRule
        {
            CategoryId = categoryId,
            MovementKey = movementKey,
            DetailsKey = detailsKey,
            CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        });
        await db.SaveChangesAsync();
    }

    private static Task<int> SeedTreasurerAsync(IServiceProvider services) =>
        MembersTestHelper.SeedMemberAsync(
            services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
}
