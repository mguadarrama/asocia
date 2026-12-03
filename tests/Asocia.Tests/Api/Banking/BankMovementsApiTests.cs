using System.Net;
using Asocia.Core.Banking;

namespace Asocia.Tests.Api.Banking;

// Endpoints de /api/v1/bank-movements: filtros, orden, totales y paginación,
// los mismos que la tabla de movimientos de Pages/Banking/Index.
public sealed class BankMovementsApiTests
{
    [Fact]
    public async Task List_ReturnsRowsAndTotalsOfEverythingFiltered()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 120m, bookingDate: new DateOnly(2027, 3, 10));
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, -45.5m,
            movement: "REBUT DOMICILIAT",
            details: "COMPRA INVENTADA",
            bookingDate: new DateOnly(2027, 3, 11));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client, $"/api/v1/bank-movements?accountId={account.Id}");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal(account.Id, body.RootElement.GetProperty("accountId").GetInt32());
        Assert.Equal("All", body.RootElement.GetProperty("kind").GetString());
        Assert.Equal(100, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(120m, body.RootElement.GetProperty("totalIncomes").GetDecimal());
        Assert.Equal(45.5m, body.RootElement.GetProperty("totalExpenses").GetDecimal());
        Assert.Equal(74.5m, body.RootElement.GetProperty("totalBalance").GetDecimal());

        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(2, rows.GetArrayLength());
        // Del más reciente al más antiguo, como la página.
        Assert.Equal("2027-03-11", rows[0].GetProperty("bookingDate").GetString());
        Assert.Equal(-45.5m, rows[0].GetProperty("amount").GetDecimal());
        Assert.Equal("Unreviewed", rows[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task List_FiltersByKindAndStatus()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 60m, bookingDate: new DateOnly(2027, 3, 1));
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, -20m,
            status: BankTransactionStatus.Categorized,
            movement: "REBUT DOMICILIAT",
            bookingDate: new DateOnly(2027, 3, 2));
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 60m,
            status: BankTransactionStatus.Matched,
            details: "PAGAMENT INVENTAT",
            bookingDate: new DateOnly(2027, 3, 3));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client,
            $"/api/v1/bank-movements?accountId={account.Id}&kind=Income&status=Unreviewed");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal(60m, rows[0].GetProperty("amount").GetDecimal());
        Assert.Equal("2027-03-01", rows[0].GetProperty("bookingDate").GetString());
    }

    [Fact]
    public async Task List_FiltersByDateRange()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 10m, bookingDate: new DateOnly(2027, 1, 15));
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 20m, bookingDate: new DateOnly(2027, 2, 15));
        await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 30m, bookingDate: new DateOnly(2027, 3, 15));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client,
            $"/api/v1/bank-movements?accountId={account.Id}&from=2027-02-01&to=2027-02-28");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal(20m, rows[0].GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task List_WithNoAccounts_ReturnsAnEmptyPage()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-movements");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal(0, body.RootElement.GetProperty("accounts").GetArrayLength());
        Assert.Equal(0, body.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(0, body.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task List_WithInvalidDate_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client, "/api/v1/bank-movements?from=15/01/2027");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "invalid_date",
            problem.RootElement.GetProperty("errors").GetProperty("from")[0].GetString());
    }

    [Fact]
    public async Task List_WithZeroPage_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-movements?page=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "min",
            problem.RootElement.GetProperty("errors").GetProperty("page")[0].GetString());
    }
}
