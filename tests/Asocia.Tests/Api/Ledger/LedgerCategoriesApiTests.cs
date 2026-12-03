using System.Net;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/ledger-categories: listado, ficha, siguiente orden, alta, edición y
// activar/desactivar, como Pages/Ledger/Categories.
public sealed class LedgerCategoriesApiTests
{
    [Fact]
    public async Task List_ReturnsCategories()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        await LedgerApiHelper.SeedCategoryAsync(fixture, name: "Agua", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedCategoryAsync(fixture, name: "Cuotas", kind: LedgerCategoryKind.Income);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/ledger-categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(2, json.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task NextSortOrder_ReturnsMaxPlusTen()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        await LedgerApiHelper.SeedCategoryAsync(
            fixture, kind: LedgerCategoryKind.Expense, sortOrder: 10);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-categories/next-sort-order?kind=Expense");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(20, json.RootElement.GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task NextSortOrder_WithoutKind_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-categories/next-sort-order");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("kind", out _));
    }

    [Fact]
    public async Task Get_Existing_ReturnsCategory()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture, name: "Luz");
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/ledger-categories/{category.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal("Luz", json.RootElement.GetProperty("name").GetString());
        Assert.Equal("Expense", json.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Get_Unknown_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/ledger-categories/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.category_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Create_WithoutSortOrder_UsesNextSlot()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        await LedgerApiHelper.SeedCategoryAsync(
            fixture, kind: LedgerCategoryKind.Income, sortOrder: 10);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/ledger-categories",
            new
            {
                name = "Donativos",
                kind = "Income",
                isActive = true,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(20, json.RootElement.GetProperty("sortOrder").GetInt32());
        Assert.Equal("Income", json.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Create_DuplicateName_Returns409()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        await LedgerApiHelper.SeedCategoryAsync(fixture, name: "Agua");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/ledger-categories",
            new
            {
                name = "Agua",
                kind = "Expense",
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.category_name_duplicate", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Create_InvalidShape_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/ledger-categories",
            new
            {
                name = "",
                kind = (string?)null,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("kind", out _));
    }

    [Fact]
    public async Task Update_Existing_ReturnsUpdated()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture, name: "Agua");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/ledger-categories/{category.Id}",
            new
            {
                name = "Agua y basura",
                sortOrder = 5,
                isActive = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal("Agua y basura", json.RootElement.GetProperty("name").GetString());
        Assert.Equal(5, json.RootElement.GetProperty("sortOrder").GetInt32());
        Assert.False(json.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal("Expense", json.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Update_Unknown_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            "/api/v1/ledger-categories/9999",
            new
            {
                name = "Otra",
                sortOrder = 10,
                isActive = true,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.category_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task ToggleActive_ChangesFlag()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client, $"/api/v1/ledger-categories/{category.Id}/toggle-active", body: null, csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindCategoryAsync(fixture, category.Id);
        Assert.False(saved!.IsActive);
    }
}
