using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Paginas de la caja de efectivo: autorizacion, antiforgery, XSS, alta de
// caja, filtros y totales del mes, y cobro de cuota en efectivo. Datos
// inventados.
[Collection("LedgerTests")]
public sealed class CashPagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Theory]
    [InlineData("/Ledger/Cash")]
    [InlineData("/Ledger/Cash/Edit?id=1")]
    [InlineData("/Ledger/CashAccounts")]
    [InlineData("/Ledger/CashAccounts/Create")]
    [InlineData("/Ledger/CashAccounts/Edit?id=1")]
    public async Task Get_AsSecretary_IsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 2, roles: Core.Members.AppRole.Secretary);

        var response = await MembersTestHelper.SendAsync(client, HttpMethod.Get, url, secretaryId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/Ledger/Cash?handler=Add")]
    [InlineData("/Ledger/Cash?handler=Delete")]
    [InlineData("/Ledger/Cash?handler=RecordFeePayment")]
    [InlineData("/Ledger/CashAccounts?handler=ToggleActive&id=1")]
    [InlineData("/Ledger/CashAccounts/Create")]
    [InlineData("/Ledger/CashAccounts/Edit?id=1")]
    public async Task Post_AsSecretary_IsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 2, roles: Core.Members.AppRole.Secretary);

        using var content = new FormUrlEncodedContent([]);
        using var request = MembersTestHelper.Authed(HttpMethod.Post, url, secretaryId);
        request.Content = content;
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/Ledger/Cash?handler=Add")]
    [InlineData("/Ledger/Cash?handler=Delete")]
    [InlineData("/Ledger/Cash?handler=RecordFeePayment")]
    [InlineData("/Ledger/CashAccounts?handler=ToggleActive&id=1")]
    [InlineData("/Ledger/CashAccounts/Create")]
    [InlineData("/Ledger/CashAccounts/Edit?id=1")]
    public async Task Post_WithoutAntiforgeryToken_IsRejected(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);

        using var content = new FormUrlEncodedContent([]);
        using var request = MembersTestHelper.Authed(HttpMethod.Post, url, treasurerId);
        request.Content = content;
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CashAccountsPage_CreatesAccountWithOpeningBalance()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/CashAccounts/Create",
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Caja de la sede",
                ["Input.OpeningBalanceText"] = "250,50",
                ["Input.OpeningDate"] = "2027-01-01",
                ["Input.IsActive"] = "true",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = await db.CashAccounts.SingleAsync();
        Assert.Equal("Caja de la sede", account.Name);
        Assert.Equal(250.50m, account.OpeningBalance);
        Assert.Equal(new DateOnly(2027, 1, 1), account.OpeningDate);
        Assert.True(account.IsActive);
    }

    [Fact]
    public async Task CashPage_ShowsRunningBalance_TotalsAndEncodesDescription()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);
        var accountId = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 100);

        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 10), "Cuota de material", 50);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 20), "Gasolina", -20);
        await AddAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 5), "<script>alert('caja')</script>", -10);

        var html = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Ledger/Cash/Index?cashAccountId={accountId}&month=2027-01");

        // Saldo actual y saldo después de cada apunte.
        Assert.Contains(Money(120m), html, StringComparison.Ordinal);
        Assert.Contains(Money(150m), html, StringComparison.Ordinal);
        Assert.Contains(Money(130m), html, StringComparison.Ordinal);
        Assert.Contains("Cuota de material", html, StringComparison.Ordinal);
        Assert.Contains("Gasolina", html, StringComparison.Ordinal);

        // Totales del filtro de enero: entradas 50, salidas 20, neto 30.
        Assert.Contains(Money(50m), html, StringComparison.Ordinal);
        Assert.Contains(Money(20m), html, StringComparison.Ordinal);
        Assert.Contains(Money(30m), html, StringComparison.Ordinal);

        // La descripción de febrero queda fuera del filtro.
        Assert.DoesNotContain("alert", html, StringComparison.Ordinal);

        // Sin filtro se ve (codificada) y nunca se interpreta como HTML.
        var rawResponse = await MembersTestHelper.SendAsync(
            client, HttpMethod.Get, $"/Ledger/Cash/Index?cashAccountId={accountId}", treasurerId);
        var raw = await rawResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script>alert", raw, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CashPage_AddsEntry_EditsIt_AndDeletesIt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services, openingBalance: 100);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Gasolina", kind: LedgerCategoryKind.Expense);

        var add = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Cash/Index?handler=Add",
            new Dictionary<string, string?>
            {
                ["cashAccountId"] = accountId.ToString(),
                ["NewEntry.Date"] = "2027-01-15",
                ["NewEntry.Description"] = "Gasolina del coche",
                ["NewEntry.Type"] = "out",
                ["NewEntry.AmountText"] = "35,40",
                ["NewEntry.CategoryId"] = categoryId.ToString(),
            });
        Assert.Equal(HttpStatusCode.Redirect, add.StatusCode);

        var entry = Assert.Single(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
        Assert.Equal(-35.40m, entry.Amount);
        Assert.Equal(categoryId, entry.CategoryId);

        var edit = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Ledger/Cash/Edit?id={entry.Id}",
            new Dictionary<string, string?>
            {
                ["Input.Date"] = "2027-01-16",
                ["Input.Description"] = "Gasolina corregida",
                ["Input.Type"] = "out",
                ["Input.AmountText"] = "30,00",
                ["Input.CategoryId"] = categoryId.ToString(),
            },
            getUrl: $"/Ledger/Cash/Edit?id={entry.Id}");
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);

        var edited = Assert.Single(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
        Assert.Equal(-30m, edited.Amount);
        Assert.Equal("Gasolina corregida", edited.Description);
        Assert.Equal(new DateOnly(2027, 1, 16), edited.Date);

        var delete = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Cash/Index?handler=Delete",
            new Dictionary<string, string?>
            {
                ["entryId"] = edited.Id.ToString(),
                ["cashAccountId"] = accountId.ToString(),
            });
        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        Assert.Empty(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
    }

    [Fact]
    public async Task CashPage_RecordsFeeInCash_AndDeletingEntryUndoesMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        var search = await MembersTestHelper.GetStringAsync(
            client, memberId,
            $"/Ledger/Cash/Index?handler=SearchMembers&q=Marta&cashAccountId={accountId}");
        Assert.Contains("Marta", search, StringComparison.Ordinal);
        Assert.Contains("Registrar cobro", search, StringComparison.Ordinal);

        var record = await ChargesTestHelper.PostFormAsync(
            client,
            memberId,
            "/Ledger/Cash/Index?handler=RecordFeePayment",
            new Dictionary<string, string?>
            {
                ["cashAccountId"] = accountId.ToString(),
                ["memberId"] = memberId.ToString(),
                ["chosenMonth"] = "2027-04-01",
                ["amountText"] = "30",
                ["date"] = "2027-04-05",
            },
            getUrl: $"/Ledger/Cash/Index?cashAccountId={accountId}");
        Assert.Equal(HttpStatusCode.Redirect, record.StatusCode);

        var entry = Assert.Single(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
        Assert.NotNull(entry.FeePaymentId);
        var april = await CashTestHelper.LoadMonthlyChargeAsync(
            factory.Services, memberId, new DateOnly(2027, 4, 1));
        Assert.Equal(30, april.Payments.Sum(p => p.Amount));

        var delete = await ChargesTestHelper.PostFormAsync(
            client,
            memberId,
            "/Ledger/Cash/Index?handler=Delete",
            new Dictionary<string, string?>
            {
                ["entryId"] = entry.Id.ToString(),
                ["cashAccountId"] = accountId.ToString(),
            });
        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);

        var pending = await CashTestHelper.LoadMonthlyChargeAsync(
            factory.Services, memberId, new DateOnly(2027, 4, 1));
        Assert.Empty(pending.Payments);
        Assert.Empty(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
    }

    [Fact]
    public async Task CashPage_RejectsExpenseCategoryForIncome()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Gasolina", kind: LedgerCategoryKind.Expense);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Cash/Index?handler=Add",
            new Dictionary<string, string?>
            {
                ["cashAccountId"] = accountId.ToString(),
                ["NewEntry.Date"] = "2027-01-15",
                ["NewEntry.Description"] = "Entrada con categoria de gasto",
                ["NewEntry.Type"] = "in",
                ["NewEntry.AmountText"] = "20,00",
                ["NewEntry.CategoryId"] = categoryId.ToString(),
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));

        var followUp = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Ledger/Cash/Index");
        Assert.Contains("No se ha podido guardar", followUp, StringComparison.Ordinal);
    }

    private static async Task AddAsync(
        IServiceProvider services, int accountId, DateOnly date, string description, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        await service.AddEntryAsync(accountId, date, description, amount, null, null);
    }

    private static string Money(decimal value) =>
        value.ToString("N2", new System.Globalization.CultureInfo("es")) + " €";

    private static HttpClient NewClient(AsociaWebFactory factory) =>
        factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
}
