using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Ledger;

// Criterio E2E de la tarea 102: crear la caja con su saldo inicial, apuntar
// un gasto y un cobro de cuota en efectivo, y ver el saldo actualizado.
[Collection("LedgerE2E")]
public sealed class CashFlowTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _treasurerId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        _treasurerId = await SeedTreasurerWithMonthlyFeeAsync(_factory.Services);

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();

        var dataPath = _factory?.DataPath;
        _factory?.Dispose();

        if (dataPath is not null)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    [Fact]
    public async Task Treasurer_CreatesCash_AddsExpenseAndFeePayment_AndSeesBalance()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Treasurer_CreatesCash_AddsExpenseAndFeePayment_AndSeesBalance));
        await Login.LoginAsAsync(page, _treasurerId);

        // 1. Crear la caja con su saldo inicial (la fecha ya viene con hoy).
        await page.GotoAsync($"{_baseUrl}Ledger/CashAccounts/Create");
        await page.GetByLabel("Nombre", new PageGetByLabelOptions { Exact = true }).FillAsync("Caja de la sede");
        await page.GetByLabel("Saldo inicial", new PageGetByLabelOptions { Exact = true }).FillAsync("100,00");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cajas de efectivo" }).WaitForAsync();
        Assert.Contains("Caja de la sede", await page.ContentAsync(), StringComparison.Ordinal);
        Assert.Contains("100,00 €", await page.ContentAsync(), StringComparison.Ordinal);

        // 2. Apuntar un gasto de 20 € en efectivo.
        await page.GotoAsync($"{_baseUrl}Ledger/Cash/Index");
        await page.Locator("h1", new PageLocatorOptions { HasText = "Caja" }).WaitForAsync();
        Assert.Contains("100,00 €", await page.ContentAsync(), StringComparison.Ordinal);

        await page.Locator("#NewEntry_Description").FillAsync("Gasolina");
        await page.Locator("#entryType").SelectOptionAsync("out");
        await page.Locator("#NewEntry_AmountText").FillAsync("20,00");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Añadir apunte" }).ClickAsync();
        await page.GetByText("Apunte añadido.").WaitForAsync();
        var afterExpense = await page.ContentAsync();
        Assert.Contains("Gasolina", afterExpense, StringComparison.Ordinal);
        Assert.Contains("80,00 €", afterExpense, StringComparison.Ordinal);

        // 3. Cobrar la cuota del mes en efectivo (30 €) con el buscador de socios.
        await page.Locator("summary", new PageLocatorOptions { HasText = "Cobro de cuota en efectivo" }).ClickAsync();
        await page.Locator("#fee-q").FillAsync("Joana");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Buscar socio", Exact = true }).ClickAsync();
        await page.GetByText("Joana Tresorera Exemple", new PageGetByTextOptions { Exact = false }).First.WaitForAsync();
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Registrar cobro" }).ClickAsync();
        await page.GetByText("Cobro registrado.").WaitForAsync();

        var afterFee = await page.ContentAsync();
        Assert.Contains("Cobro de cuota", afterFee, StringComparison.Ordinal);
        Assert.Contains("110,00 €", afterFee, StringComparison.Ordinal);

        // 4. La cifra de Inicio muestra el saldo de caja.
        await page.GotoAsync($"{_baseUrl}Index");
        var home = await page.ContentAsync();
        Assert.Contains("Saldo de caja", home, StringComparison.Ordinal);
        Assert.Contains("110,00 €", home, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    private static async Task<int> SeedTreasurerWithMonthlyFeeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

        var feeType = new FeeType
        {
            Name = "Cuota mensual",
            Kind = FeeKind.Periodic,
            Period = FeePeriod.Monthly,
            DefaultAmount = 30,
            IsActive = true,
            DueDay = 10,
            EarlyPaymentDays = 0,
        };
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = new Member
        {
            MemberNumber = 1001,
            FirstName = "Joana",
            LastName = "Tresorera Exemple",
            Alias = "Joana",
            Email = "tresorera@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            RecurringFeeTypeId = feeType.Id,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(member);
        await db.SaveChangesAsync();

        db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = AppRole.Treasurer });
        await db.SaveChangesAsync();
        return member.Id;
    }
}
