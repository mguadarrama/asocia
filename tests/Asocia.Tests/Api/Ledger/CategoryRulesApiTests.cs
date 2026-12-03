using System.Net;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/category-rules: las reglas aprendidas, cambiarles la categoría y
// borrarlas, como Pages/Ledger/Rules.
public sealed class CategoryRulesApiTests
{
    [Fact]
    public async Task List_ReturnsRulesWithCategories()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedRuleAsync(fixture, category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/category-rules");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var rule = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("REBUT", rule.GetProperty("movementKey").GetString());
        Assert.Equal("ASSEGURANCA LOCAL", rule.GetProperty("detailsKey").GetString());
        Assert.Equal(category.Id, rule.GetProperty("categoryId").GetInt32());
        Assert.Equal(1, rule.GetProperty("categories").GetArrayLength());
    }

    [Fact]
    public async Task ChangeCategory_Compatible_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var current = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense, sortOrder: 10);
        var target = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Mantenimiento", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        var rule = await LedgerApiHelper.SeedRuleAsync(fixture, current.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/category-rules/{rule.Id}/category",
            new { categoryId = target.Id },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindRuleAsync(fixture, rule.Id);
        Assert.Equal(target.Id, saved!.CategoryId);
    }

    [Fact]
    public async Task ChangeCategory_KindMismatch_Returns400()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var expense = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var income = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Donativos", kind: LedgerCategoryKind.Income);
        var rule = await LedgerApiHelper.SeedRuleAsync(fixture, expense.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/category-rules/{rule.Id}/category",
            new { categoryId = income.Id },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.category_kind_mismatch", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task ChangeCategory_WithoutCategory_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        var rule = await LedgerApiHelper.SeedRuleAsync(fixture, category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/category-rules/{rule.Id}/category",
            new { categoryId = (int?)null },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("categoryId", out _));
    }

    [Fact]
    public async Task ChangeCategory_UnknownRule_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            "/api/v1/category-rules/9999/category",
            new { categoryId = category.Id },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.rule_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Delete_Existing_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        var rule = await LedgerApiHelper.SeedRuleAsync(fixture, category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.DeleteAsync(
            client, $"/api/v1/category-rules/{rule.Id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await LedgerApiHelper.FindRuleAsync(fixture, rule.Id));
    }

    [Fact]
    public async Task Delete_Unknown_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.DeleteAsync(
            client, "/api/v1/category-rules/9999", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
