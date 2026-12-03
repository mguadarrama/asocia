using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/ledger-movements: la cola de Clasificar (tarjetas, sugerencias y
// paginación), clasificar, deshacer, aplicar todas las sugerencias y la
// pantalla de Movimientos ya clasificados.
public sealed class LedgerMovementsApiTests
{
    [Fact]
    public async Task Pending_ReturnsCardsWithSuggestions()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedRuleAsync(fixture, category.Id);
        await LedgerApiHelper.SeedTransactionAsync(fixture, amount: -50m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-movements/pending");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(1, json.RootElement.GetProperty("totalPending").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("suggestedCount").GetInt32());
        Assert.Equal(25, json.RootElement.GetProperty("pageSize").GetInt32());
        var card = Assert.Single(json.RootElement.GetProperty("cards").EnumerateArray());
        Assert.Equal(category.Id, card.GetProperty("suggested").GetProperty("id").GetInt32());
        Assert.True(card.GetProperty("categories").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Pending_InvalidPage_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-movements/pending?pageNumber=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("pageNumber", out _));
    }

    [Fact]
    public async Task Classify_Valid_Returns204AndLearnsRule()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(fixture, amount: -50m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/ledger-movements/{transaction.Id}/classify",
            new { categoryId = category.Id, learn = "MovementAndDetails" },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Equal(category.Id, saved!.CategoryId);
        Assert.Equal(BankTransactionStatus.Categorized, saved.Status);
        Assert.Single(await LedgerApiHelper.LoadRulesAsync(fixture));
    }

    [Fact]
    public async Task Classify_UnknownTransaction_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/ledger-movements/9999/classify",
            new { categoryId = category.Id },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.transaction_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Classify_NotClassifiable_Returns409()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, kind: LedgerCategoryKind.Income);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture, amount: 50m, status: BankTransactionStatus.Matched);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/ledger-movements/{transaction.Id}/classify",
            new { categoryId = category.Id },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.transaction_not_classifiable", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Classify_WithoutCategory_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(fixture, amount: -50m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/ledger-movements/{transaction.Id}/classify",
            new { categoryId = (int?)null },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("categoryId", out _));
    }

    [Fact]
    public async Task Unclassify_Classified_Returns204AndClearsCategory()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            categoryId: category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client, $"/api/v1/ledger-movements/{transaction.Id}/unclassify", body: null, csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Null(saved!.CategoryId);
        Assert.Equal(BankTransactionStatus.Unreviewed, saved.Status);
    }

    [Fact]
    public async Task ApplySuggestions_ClassifiesMatchingPending()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        await LedgerApiHelper.SeedRuleAsync(fixture, category.Id);
        await LedgerApiHelper.SeedTransactionAsync(fixture, amount: -50m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client, "/api/v1/ledger-movements/classify-suggestions", body: null, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(1, json.RootElement.GetProperty("classified").GetInt32());
    }

    [Fact]
    public async Task List_ReturnsClassifiedMovementsWithTotals()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            categoryId: category.Id,
            bookingDate: new DateOnly(2027, 3, 10));
        await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -20m,
            status: BankTransactionStatus.Categorized,
            categoryId: category.Id,
            bookingDate: new DateOnly(2027, 4, 10));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-movements?year=2027");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(2027, json.RootElement.GetProperty("year").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(70m, json.RootElement.GetProperty("totalExpenses").GetDecimal());
        Assert.Equal(0m, json.RootElement.GetProperty("totalIncomes").GetDecimal());
        Assert.Single(json.RootElement.GetProperty("totals").EnumerateArray());
    }

    [Fact]
    public async Task ChangeCategory_ClassifiedMovement_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var current = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense, sortOrder: 10);
        var target = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Mantenimiento", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            categoryId: current.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/ledger-movements/{transaction.Id}/category",
            new { categoryId = target.Id },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Equal(target.Id, saved!.CategoryId);
    }

    [Fact]
    public async Task RemoveCategory_ClassifiedMovement_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            categoryId: category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.DeleteAsync(
            client, $"/api/v1/ledger-movements/{transaction.Id}/category", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Null(saved!.CategoryId);
    }
}
