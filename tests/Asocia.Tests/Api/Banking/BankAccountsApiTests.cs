using System.Net;
using Asocia.Core.Banking;

namespace Asocia.Tests.Api.Banking;

// Endpoints de /api/v1/bank-accounts. Datos inventados; el IBAN de ejemplo
// no es de ninguna cuenta real.
public sealed class BankAccountsApiTests
{
    [Fact]
    public async Task List_ReturnsAccountsWithMaskedIban()
    {
        using var fixture = new ApiFixture();
        var primera = await BankingApiHelper.SeedAccountAsync(
            fixture, displayName: "Cuenta A", iban: "ES1111111111111111111111");
        var segunda = await BankingApiHelper.SeedAccountAsync(
            fixture, displayName: "Cuenta B", iban: "ES2222222222222222222222");
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-accounts");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        var items = body.RootElement.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(primera.Id, items[0].GetProperty("id").GetInt32());
        Assert.Equal("Cuenta A", items[0].GetProperty("displayName").GetString());

        var masked = items[0].GetProperty("maskedIban").GetString();
        Assert.NotNull(masked);
        Assert.NotEqual("ES1111111111111111111111", masked);
        Assert.Contains("1111", masked, StringComparison.Ordinal);
        Assert.Equal(segunda.Id, items[1].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Get_ReturnsTheFullIban()
    {
        using var fixture = new ApiFixture();
        var account = await BankingApiHelper.SeedAccountAsync(
            fixture, displayName: "Cuenta principal", iban: "ES3333333333333333333333");
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client, $"/api/v1/bank-accounts/{account.Id}");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal(account.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("ES3333333333333333333333", body.RootElement.GetProperty("iban").GetString());
        Assert.Equal("caixabank", body.RootElement.GetProperty("parserKey").GetString());
        Assert.Equal("Cuenta principal", body.RootElement.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Get_UnknownAccount_ReturnsAccountNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-accounts/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("banking.account_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Rename_UpdatesTheDisplayName()
    {
        using var fixture = new ApiFixture();
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PutAsync(
            client,
            $"/api/v1/bank-accounts/{account.Id}",
            new { displayName = "  Cuenta renombrada  " },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await BankingApiHelper.FindAccountAsync(fixture, account.Id);
        Assert.NotNull(saved);
        Assert.Equal("Cuenta renombrada", saved!.DisplayName);
    }

    [Fact]
    public async Task Rename_WithEmptyName_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PutAsync(
            client,
            $"/api/v1/bank-accounts/{account.Id}",
            new { displayName = "   " },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("displayName")[0].GetString());
    }

    [Fact]
    public async Task Rename_WithTooLongName_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PutAsync(
            client,
            $"/api/v1/bank-accounts/{account.Id}",
            new { displayName = new string('a', 101) },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "max_length",
            problem.RootElement.GetProperty("errors").GetProperty("displayName")[0].GetString());
    }

    [Fact]
    public async Task Rename_UnknownAccount_ReturnsAccountNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PutAsync(
            client, "/api/v1/bank-accounts/9999", new { displayName = "Otra" }, csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("banking.account_not_found", problem.RootElement.GetProperty("code").GetString());
    }
}
