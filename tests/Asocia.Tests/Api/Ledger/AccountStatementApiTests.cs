using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/account-statement: el Estado de cuentas con los mismos filtros y
// totales que Pages/Ledger/Statement.
public sealed class AccountStatementApiTests
{
    [Fact]
    public async Task Get_EmptyPeriod_ReturnsReport()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?from=2027-01-01&to=2027-03-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal("2027-01-01", json.RootElement.GetProperty("from").GetString());
        Assert.Equal("2027-03-31", json.RootElement.GetProperty("to").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("months").GetArrayLength());
        Assert.Equal(0m, json.RootElement.GetProperty("openingTotal").GetDecimal());
        Assert.Equal(0m, json.RootElement.GetProperty("totalIncomes").GetDecimal());
        Assert.Equal(0m, json.RootElement.GetProperty("totalExpenses").GetDecimal());
    }

    [Fact]
    public async Task Get_ThisYearRange_ResolvesFromServerToday()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?range=year");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        // El reloj de los tests está en 2027-04-01 12:00 UTC.
        Assert.Equal("2027-01-01", json.RootElement.GetProperty("from").GetString());
        Assert.Equal("2027-04-01", json.RootElement.GetProperty("to").GetString());
    }

    [Fact]
    public async Task Get_WithBankAndCashMovements_ReturnsTotals()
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
            bookingDate: new DateOnly(2027, 2, 10));
        var account = await LedgerApiHelper.SeedCashAccountAsync(
            fixture, openingBalance: 0);
        await LedgerApiHelper.SeedCashEntryAsync(
            fixture, account.Id, amount: 30, date: new DateOnly(2027, 2, 15));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?from=2027-02-01&to=2027-02-28");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(50m, json.RootElement.GetProperty("totalExpenses").GetDecimal());
        Assert.Equal(30m, json.RootElement.GetProperty("totalIncomes").GetDecimal());
        Assert.Single(
            json.RootElement.GetProperty("expenseTotals").EnumerateArray(),
            total => total.GetProperty("kind").GetString() == "Category");
    }

    [Fact]
    public async Task Get_InvalidDate_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?from=01/02/2027");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("from", out _));
    }

    [Fact]
    public async Task Get_InvalidRange_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?range=inventado");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("range", out _));
    }
}
