using System.Net;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/cash-accounts: listado con saldo, ficha, alta, edición y
// activar/desactivar, como Pages/Ledger/CashAccounts.
public sealed class CashAccountsApiTests
{
    [Fact]
    public async Task List_ReturnsAccountsWithBalance()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(
            fixture, name: "Caja", openingBalance: 100);
        await LedgerApiHelper.SeedCashEntryAsync(fixture, account.Id, amount: 20);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/cash-accounts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Caja", item.GetProperty("name").GetString());
        Assert.Equal(120m, item.GetProperty("balance").GetDecimal());
        Assert.True(item.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Get_ExistingAccount_ReturnsDetails()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/cash-accounts/{account.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(account.Id, json.RootElement.GetProperty("id").GetInt32());
        Assert.Equal(100m, json.RootElement.GetProperty("openingBalance").GetDecimal());
        Assert.Equal(
            "2027-01-01", json.RootElement.GetProperty("openingDate").GetString());
    }

    [Fact]
    public async Task Get_UnknownAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/cash-accounts/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.cash_account_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Create_ValidAccount_Returns201()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-accounts",
            new
            {
                name = "Caja nueva",
                openingBalance = 50.25m,
                openingDate = "2027-01-15",
                isActive = true,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var id = json.RootElement.GetProperty("id").GetInt32();
        var saved = await LedgerApiHelper.FindCashAccountAsync(fixture, id);
        Assert.NotNull(saved);
        Assert.Equal("Caja nueva", saved!.Name);
        Assert.Equal(50.25m, saved.OpeningBalance);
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
            "/api/v1/cash-accounts",
            new
            {
                name = "",
                openingBalance = 1.005m,
                openingDate = (string?)null,
                isActive = true,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("openingBalance", out _));
        Assert.True(errors.TryGetProperty("openingDate", out _));
    }

    [Fact]
    public async Task Create_DuplicateName_Returns409()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        await LedgerApiHelper.SeedCashAccountAsync(fixture, name: "Caja");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-accounts",
            new
            {
                name = "Caja",
                openingBalance = 0m,
                openingDate = "2027-01-01",
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.cash_account_name_duplicate", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Update_ExistingAccount_ReturnsUpdated()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/cash-accounts/{account.Id}",
            new
            {
                name = "Caja de mano",
                openingBalance = 75m,
                openingDate = "2027-02-01",
                isActive = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal("Caja de mano", json.RootElement.GetProperty("name").GetString());
        Assert.False(json.RootElement.GetProperty("isActive").GetBoolean());
        var saved = await LedgerApiHelper.FindCashAccountAsync(fixture, account.Id);
        Assert.Equal(75m, saved!.OpeningBalance);
    }

    [Fact]
    public async Task Update_UnknownAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            "/api/v1/cash-accounts/9999",
            new
            {
                name = "Otra",
                openingBalance = 0m,
                openingDate = "2027-01-01",
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.cash_account_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task ToggleActive_ChangesFlag()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client, $"/api/v1/cash-accounts/{account.Id}/toggle-active", body: null, csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await LedgerApiHelper.FindCashAccountAsync(fixture, account.Id);
        Assert.False(saved!.IsActive);
    }
}
