using System.Net;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Api.Ledger;

// /api/v1/cash-entries: la pantalla de Caja (filtros, filas con saldo
// acumulado y totales), la edición de un apunte, el alta y el borrado, el
// buscador de socios y el cobro de una cuota en efectivo.
public sealed class CashEntriesApiTests
{
    [Fact]
    public async Task List_ReturnsPageWithFiltersAndTotals()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(
            fixture, openingBalance: 100);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, name: "Material", kind: LedgerCategoryKind.Expense);
        await LedgerApiHelper.SeedCashEntryAsync(
            fixture, account.Id, amount: 30, date: new DateOnly(2027, 2, 10));
        await LedgerApiHelper.SeedCashEntryAsync(
            fixture, account.Id, amount: -10, date: new DateOnly(2027, 2, 20),
            description: "Compra", categoryId: category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/cash-entries?cashAccountId={account.Id}&month=2027-02");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(account.Id, json.RootElement.GetProperty("accountId").GetInt32());
        Assert.Equal(120m, json.RootElement.GetProperty("currentBalance").GetDecimal());
        Assert.Equal(30m, json.RootElement.GetProperty("totalIncomes").GetDecimal());
        Assert.Equal(10m, json.RootElement.GetProperty("totalExpenses").GetDecimal());
        Assert.Equal(20m, json.RootElement.GetProperty("totalNet").GetDecimal());
        Assert.Equal(2, json.RootElement.GetProperty("rows").GetArrayLength());
        Assert.True(json.RootElement.GetProperty("months").GetArrayLength() > 0);
    }

    [Fact]
    public async Task List_InvalidMonth_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/cash-entries?month=2027-13");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("month", out _));
    }

    [Fact]
    public async Task GetEntry_ReturnsEditForm()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(fixture);
        var entry = await LedgerApiHelper.SeedCashEntryAsync(
            fixture, account.Id, categoryId: category.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/cash-entries/{entry.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var saved = json.RootElement.GetProperty("entry");
        Assert.Equal(entry.Id, saved.GetProperty("id").GetInt32());
        Assert.False(saved.GetProperty("isFeePayment").GetBoolean());
        Assert.Equal(1, json.RootElement.GetProperty("categories").GetArrayLength());
    }

    [Fact]
    public async Task GetEntry_Unknown_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/cash-entries/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.cash_entry_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Create_ValidEntry_Returns201()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-entries",
            new
            {
                cashAccountId = account.Id,
                date = "2027-02-15",
                description = "Venta de camisetas",
                amount = 45.50m,
                categoryId = (int?)null,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var id = json.RootElement.GetProperty("id").GetInt32();
        var saved = await LedgerApiHelper.FindCashEntryAsync(fixture, id);
        Assert.NotNull(saved);
        Assert.Equal(45.50m, saved!.Amount);
        Assert.Equal("Venta de camisetas", saved.Description);
    }

    [Fact]
    public async Task Create_ZeroAmount_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-entries",
            new
            {
                cashAccountId = account.Id,
                date = "2027-02-15",
                description = "Nada",
                amount = 0m,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("amount", out _));
    }

    [Fact]
    public async Task Create_ExpenseCategoryForIncome_ReturnsOperationNotAllowed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        var category = await LedgerApiHelper.SeedCategoryAsync(
            fixture, kind: LedgerCategoryKind.Expense);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-entries",
            new
            {
                cashAccountId = account.Id,
                date = "2027-02-15",
                description = "Cobro",
                amount = 10m,
                categoryId = category.Id,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.operation_not_allowed", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Update_ExistingEntry_ReturnsUpdated()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        var entry = await LedgerApiHelper.SeedCashEntryAsync(fixture, account.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            $"/api/v1/cash-entries/{entry.Id}",
            new
            {
                date = "2027-02-12",
                description = "Material de oficina",
                amount = -25.75m,
                categoryId = (int?)null,
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        Assert.Equal(-25.75m, json.RootElement.GetProperty("amount").GetDecimal());
        var saved = await LedgerApiHelper.FindCashEntryAsync(fixture, entry.Id);
        Assert.Equal("Material de oficina", saved!.Description);
    }

    [Fact]
    public async Task Update_UnknownEntry_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PutAsync(
            client,
            "/api/v1/cash-entries/9999",
            new
            {
                date = "2027-02-12",
                description = "Nada",
                amount = 1m,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Delete_ExistingEntry_Returns204()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        var entry = await LedgerApiHelper.SeedCashEntryAsync(fixture, account.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.DeleteAsync(
            client, $"/api/v1/cash-entries/{entry.Id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await LedgerApiHelper.FindCashEntryAsync(fixture, entry.Id));
    }

    [Fact]
    public async Task Delete_UnknownEntry_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.DeleteAsync(
            client, "/api/v1/cash-entries/9999", csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task SearchFeeMembers_ReturnsMemberWithMonths()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var member = await LedgerApiHelper.SeedMonthlyMemberAsync(fixture, amount: 30);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/cash-entries/fee-members?q={member.MemberNumber}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Marta Puig Soler", item.GetProperty("name").GetString());
        Assert.True(item.GetProperty("hasMonthlyFee").GetBoolean());
        Assert.True(item.GetProperty("months").GetArrayLength() > 0);
    }

    [Fact]
    public async Task RecordFeePayment_Valid_ReturnsCreatedEntries()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var member = await LedgerApiHelper.SeedMonthlyMemberAsync(fixture, amount: 30);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-entries/fee-payments",
            new
            {
                memberId = member.Id,
                month = "2027-04-01",
                amount = 30m,
                date = "2027-04-05",
                cashAccountId = account.Id,
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var entry = Assert.Single(json.RootElement.GetProperty("entries").EnumerateArray());
        Assert.True(entry.GetProperty("isFeePayment").GetBoolean());
        Assert.Equal(30m, entry.GetProperty("amount").GetDecimal());
        Assert.Equal("2027-04-05", entry.GetProperty("date").GetString());

        // El nombre del socio del apunte sale de su ficha, no de la
        // descripción (decisión de la tarea 060).
        var pageResponse = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/cash-entries?cashAccountId={account.Id}&month=2027-04");
        using var page = await LedgerApiHelper.ReadJsonAsync(pageResponse);
        var row = Assert.Single(page.RootElement.GetProperty("rows").EnumerateArray());
        Assert.Equal("Marta Puig Soler", row.GetProperty("memberName").GetString());
    }

    [Fact]
    public async Task RecordFeePayment_UnknownMember_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.PostAsync(
            client,
            "/api/v1/cash-entries/fee-payments",
            new
            {
                memberId = 9999,
                month = "2027-04-01",
                amount = 30m,
                date = "2027-04-05",
                cashAccountId = account.Id,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("ledger.not_found", LedgerApiHelper.Code(problem));
    }
}
