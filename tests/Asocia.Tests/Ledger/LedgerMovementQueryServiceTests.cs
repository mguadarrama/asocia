using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Lecturas de Clasificar y de Movimientos (tarea 213): cola paginada,
// sugerencias, filtros por tipo y ano y totales por categoria. SQLite real
// y datos inventados.
[Collection("LedgerTests")]
public sealed class LedgerMovementQueryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ILedgerMovementQueryService Query(IServiceProvider services) =>
        services.GetRequiredService<ILedgerMovementQueryService>();

    [Fact]
    public async Task GetClassificationQueueAsync_PaginatesTwentyFiveOldestFirst()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        for (var i = 0; i < 30; i++)
        {
            await LedgerTestHelper.SeedTransactionAsync(
                factory.Services,
                -10m,
                movement: "REBUT",
                details: $"MOVIMENT {i:00}",
                bookingDate: new DateOnly(2027, 1, 1).AddDays(i));
        }

        using var scope = factory.Services.CreateScope();
        var query = Query(scope.ServiceProvider);

        var first = await query.GetClassificationQueueAsync(new ClassificationQueueQuery());
        Assert.Equal(1, first.PageNumber);
        Assert.Equal(2, first.PageCount);
        Assert.Equal(30, first.TotalPending);
        Assert.Equal(25, first.Cards.Count);
        Assert.Equal("MOVIMENT 00", first.Cards[0].Transaction.Details);
        Assert.Equal("MOVIMENT 24", first.Cards[^1].Transaction.Details);

        var second = await query.GetClassificationQueueAsync(
            new ClassificationQueueQuery(PageNumber: 2));
        Assert.Equal(2, second.PageNumber);
        Assert.Equal("MOVIMENT 25", second.Cards[0].Transaction.Details);
        Assert.Equal(5, second.Cards.Count);
        Assert.DoesNotContain(second.Cards, c => c.Transaction.Details == "MOVIMENT 00");
    }

    [Fact]
    public async Task GetClassificationQueueAsync_FiltersKindAndCountsSuggestions()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var expense = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var income = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Donativos", kind: LedgerCategoryKind.Income, sortOrder: 20);
        await SeedRuleAsync(factory.Services, expense, movementKey: "REBUT");
        await SeedRuleAsync(factory.Services, income, movementKey: "TRANSFER");

        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -40m, movement: "REBUT", details: "ASSEGURANCA");
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, BankTransactionStatus.NotAFee,
            movement: "TRANSFER", details: "DONATIU");
        // Un ingreso sin revisar sigue en Revisar ingresos: no se clasifica aqui.
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 30m, movement: "TRANSFER", details: "PENDENT");

        using var scope = factory.Services.CreateScope();
        var query = Query(scope.ServiceProvider);

        var all = await query.GetClassificationQueueAsync(new ClassificationQueueQuery());
        Assert.Equal("all", all.Kind);
        Assert.Equal(2, all.TotalPending);
        Assert.Equal(2, all.SuggestedCount);

        var expenses = await query.GetClassificationQueueAsync(
            new ClassificationQueueQuery(Kind: "expense"));
        var card = Assert.Single(expenses.Cards);
        Assert.Equal(-40m, card.Transaction.Amount);
        Assert.Equal("Seguros", card.Suggested?.Name);
        Assert.Equal(["Seguros"], card.Categories.Select(c => c.Name).ToArray());

        var incomes = await query.GetClassificationQueueAsync(
            new ClassificationQueueQuery(Kind: "income"));
        var incomeCard = Assert.Single(incomes.Cards);
        Assert.Equal("Donativos", incomeCard.Suggested?.Name);
        Assert.Equal(["Donativos"], incomeCard.Categories.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task GetClassificationQueueAsync_TransferCategoriesFitBothSigns()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Gastos", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 20m, BankTransactionStatus.NotAFee,
            movement: "INGRES", details: "");

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetClassificationQueueAsync(
            new ClassificationQueueQuery(Kind: "income"));

        var card = Assert.Single(page.Cards);
        Assert.True(card.DetailsEmpty);
        Assert.Null(card.Suggested);
        Assert.Equal(["Traspaso"], card.Categories.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task GetClassificationQueueAsync_WithoutAccounts_IsEmpty()
    {
        using var factory = new AsociaWebFactory(_data.Path);

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetClassificationQueueAsync(
            new ClassificationQueueQuery());

        Assert.Null(page.AccountId);
        Assert.Empty(page.Cards);
        Assert.Equal(1, page.PageCount);
        Assert.Equal(1, page.PageNumber);
    }

    [Fact]
    public async Task GetClassifiedAsync_FiltersByYear_AndTotalsWholeYear()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var expense = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Mantenimiento");
        var income = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvenciones", kind: LedgerCategoryKind.Income, sortOrder: 20);

        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -100m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MANTENIMENT", categoryId: expense,
            bookingDate: new DateOnly(2027, 1, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -50m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MANTENIMENT DOS", categoryId: expense,
            bookingDate: new DateOnly(2027, 2, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 200m, BankTransactionStatus.Categorized,
            movement: "TRANSFER", details: "SUBVENCIO", categoryId: income,
            bookingDate: new DateOnly(2027, 3, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -999m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MOVIMENT 2026", categoryId: expense,
            bookingDate: new DateOnly(2026, 5, 10));

        using var scope = factory.Services.CreateScope();
        var query = Query(scope.ServiceProvider);

        var page = await query.GetClassifiedAsync(2027, null);
        Assert.Equal(2027, page.Year);
        Assert.Equal([2027, 2026], page.Years.ToArray());
        Assert.Equal(3, page.Rows.Count);
        Assert.DoesNotContain(page.Rows, r => r.Transaction.Details == "MOVIMENT 2026");
        Assert.Equal(150m, page.TotalExpenses);
        Assert.Equal(200m, page.TotalIncomes);
        Assert.Equal(2, page.Totals.Count);

        // Sin ano se usa el actual del TimeProvider (2027).
        var current = await query.GetClassifiedAsync(null, null);
        Assert.Equal(2027, current.Year);
    }

    [Fact]
    public async Task GetClassifiedAsync_CategoryFilterChangesRowsButNotTotals()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var water = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var light = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Luz", sortOrder: 20);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -100m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "AIGUA", categoryId: water,
            bookingDate: new DateOnly(2027, 1, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -40m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "LLUM", categoryId: light,
            bookingDate: new DateOnly(2027, 2, 10));

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetClassifiedAsync(2027, water);

        Assert.Equal(water, page.CategoryId);
        var row = Assert.Single(page.Rows);
        Assert.Equal("Agua", row.Category?.Name);
        Assert.Equal(["Agua", "Luz"], row.Options.Select(o => o.Name).ToArray());

        // Los totales son del ano completo, no del filtro.
        Assert.Equal(140m, page.TotalExpenses);
        Assert.Equal(2, page.Totals.Count);
    }

    [Fact]
    public async Task GetClassifiedAsync_InactiveCurrentCategory_StaysInOptions()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var old = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Antigua", isActive: false);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -10m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "REBUT ANTIC", categoryId: old,
            bookingDate: new DateOnly(2027, 1, 10));

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetClassifiedAsync(2027, null);

        var row = Assert.Single(page.Rows);
        Assert.Equal("Antigua", row.Category?.Name);
        Assert.Equal(["Antigua"], row.Options.Select(o => o.Name).ToArray());
    }

    private static async Task SeedRuleAsync(
        IServiceProvider services, int categoryId, string movementKey, string? detailsKey = null)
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
}
