using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Pages;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Services;

// IBankMovementService con SQLite real: filtros, orden, paginación, totales,
// búsqueda y la asignación de cada fila. Datos inventados.
public sealed class BankMovementServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    [Fact]
    public async Task ListAsync_DefaultAccount_OrdersNewestFirst_AndPaginates()
    {
        using var factory = CreateFactory();
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 10m, details: "MOVIMENT GENER",
            bookingDate: new DateOnly(2027, 3, 1));
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 20m, details: "MOVIMENT MIG",
            bookingDate: new DateOnly(2027, 3, 15));
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 30m, details: "MOVIMENT NOU",
            bookingDate: new DateOnly(2027, 3, 20));

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var page = await service.ListAsync(new BankMovementQuery(PageSize: 2));

        Assert.Equal(accountId, page.AccountId);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.PageCount);
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(["MOVIMENT NOU", "MOVIMENT MIG"], page.Rows.Select(r => r.Details));

        var second = await service.ListAsync(new BankMovementQuery(PageSize: 2, Page: 2));
        Assert.Equal(2, second.PageNumber);
        Assert.Equal(["MOVIMENT GENER"], second.Rows.Select(r => r.Details));

        var clamped = await service.ListAsync(new BankMovementQuery(PageSize: 2, Page: 99));
        Assert.Equal(2, clamped.PageNumber);
    }

    [Fact]
    public async Task ListAsync_FiltersByKindStatusAndDates()
    {
        using var factory = CreateFactory();
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 40m, details: "INGRES GENER",
            bookingDate: new DateOnly(2027, 1, 10));
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -15m, details: "DESPESA",
            bookingDate: new DateOnly(2027, 2, 10));
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Mantenimiento");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -30m, BankTransactionStatus.Categorized, details: "FACTURA",
            bookingDate: new DateOnly(2027, 2, 20), categoryId: categoryId);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var income = await service.ListAsync(new BankMovementQuery(Kind: "income"));
        Assert.Equal(["INGRES GENER"], income.Rows.Select(r => r.Details));
        Assert.Equal("income", income.Kind);

        var expenses = await service.ListAsync(new BankMovementQuery(Kind: "expense"));
        Assert.Equal(["FACTURA", "DESPESA"], expenses.Rows.Select(r => r.Details));

        var categorized = await service.ListAsync(new BankMovementQuery(Status: "Categorized"));
        Assert.Equal(["FACTURA"], categorized.Rows.Select(r => r.Details));
        Assert.Equal(BankTransactionStatus.Categorized, categorized.Status);

        var february = await service.ListAsync(new BankMovementQuery(
            From: new DateOnly(2027, 2, 1), To: new DateOnly(2027, 2, 15)));
        Assert.Equal(["DESPESA"], february.Rows.Select(r => r.Details));

        var nonsense = await service.ListAsync(new BankMovementQuery(Kind: "otro", Status: "NoExiste"));
        Assert.Equal("all", nonsense.Kind);
        Assert.Null(nonsense.Status);
        Assert.Equal(3, nonsense.TotalCount);
    }

    [Fact]
    public async Task ListAsync_Search_FindsBankTextMemberAliasAndCategoryName()
    {
        using var factory = CreateFactory();
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services, accountId, alias: "Sebas", firstName: "Sebastià", lastName: "Puig Soler");
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Mantenimiento");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -40m, BankTransactionStatus.Categorized,
            details: "FACTURA DEL LOCAL", categoryId: categoryId);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 12m, details: "DONATIU PARTICULAR");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var byAlias = await service.ListAsync(new BankMovementQuery(Search: "Sebas"));
        Assert.Equal(["QUOTA"], byAlias.Rows.Select(r => r.Details));

        var byName = await service.ListAsync(new BankMovementQuery(Search: "Sebastià"));
        Assert.Single(byName.Rows);

        var byCategory = await service.ListAsync(new BankMovementQuery(Search: "Mantenimiento"));
        Assert.Equal(["FACTURA DEL LOCAL"], byCategory.Rows.Select(r => r.Details));

        var byText = await service.ListAsync(new BankMovementQuery(Search: "DONATIU"));
        Assert.Equal(["DONATIU PARTICULAR"], byText.Rows.Select(r => r.Details));
        Assert.Equal("DONATIU", byText.Search);
    }

    [Fact]
    public async Task ListAsync_Totals_CoverAllFilteredRows_NotOnlyThePage()
    {
        using var factory = CreateFactory();
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        for (var i = 0; i < 5; i++)
        {
            await BankingPagesHelper.SeedTransactionAsync(
                factory.Services, accountId, 100m, details: $"INGRES {i}",
                bookingDate: new DateOnly(2027, 2, 1 + i));
        }

        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -25m, details: "DESPESA",
            bookingDate: new DateOnly(2027, 2, 10));

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var page = await service.ListAsync(new BankMovementQuery(PageSize: 2));

        Assert.Equal(2, page.Rows.Count);
        Assert.Equal(500m, page.TotalIncomes);
        Assert.Equal(25m, page.TotalExpenses);
        Assert.Equal(475m, page.TotalBalance);
    }

    [Fact]
    public async Task ListAsync_ShowsAssignedMemberConceptsAndCategory()
    {
        using var factory = CreateFactory();
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var matched = await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services, accountId, alias: "Sebas", firstName: "Sebastià", lastName: "Puig Soler");
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Seguros");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -40m, BankTransactionStatus.Categorized,
            details: "REBUT SEGUR", categoryId: categoryId);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var page = await service.ListAsync(new BankMovementQuery());

        var income = page.Rows.Single(r => r.Status == BankTransactionStatus.Matched);
        Assert.Equal(matched.MemberId, income.MemberId);
        Assert.Equal("Sebas", income.MemberAlias);
        Assert.Equal("Sebastià Puig Soler", income.MemberName);
        Assert.Equal(["2027-03", "2027-04"], income.Concepts);

        var expense = page.Rows.Single(r => r.Status == BankTransactionStatus.Categorized);
        Assert.Equal(categoryId, expense.CategoryId);
        Assert.Equal("Seguros", expense.CategoryName);
        Assert.Null(expense.MemberId);
    }

    [Fact]
    public async Task ListAsync_WithoutAccounts_ReturnsAnEmptyPage()
    {
        using var factory = CreateFactory();

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        var page = await service.ListAsync(new BankMovementQuery());

        Assert.Empty(page.Accounts);
        Assert.Null(page.AccountId);
        Assert.Empty(page.Rows);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(1, page.PageCount);
    }
}
