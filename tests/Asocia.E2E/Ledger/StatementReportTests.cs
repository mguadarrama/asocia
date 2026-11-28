using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Ledger;

// Criterio E2E de la tarea 103: abrir el estado de cuentas con datos
// inventados, ver los saldos y el resumen mensual, y comprobar que al
// imprimir se ocultan la cabecera y los filtros. Datos inventados.
[Collection("LedgerE2E")]
public sealed class StatementReportTests(ITestOutputHelper output) : IAsyncLifetime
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
        _baseUrl = starter.BaseAddress?.ToString()
            ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        _treasurerId = await SeedAsync(_factory.Services);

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
    public async Task Board_SeesBalancesAndMonthlySummary_AndPrintHidesChrome()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Board_SeesBalancesAndMonthlySummary_AndPrintHidesChrome));
        await Login.LoginAsAsync(page, _treasurerId);

        await page.GotoAsync($"{_baseUrl}Ledger/Statement");
        await page.GetByRole(
            AriaRole.Heading,
            new PageGetByRoleOptions { Name = "Estado de cuentas", Exact = true }).WaitForAsync();

        var content = await page.ContentAsync();
        Assert.Contains("Del 01/01/2027 al 01/04/2027", content, StringComparison.Ordinal);
        // Saldos inicial y final de las tarjetas (banco 1.500, caja 100;
        // cierre banco 1.520, caja 130).
        Assert.Contains("1.600,00 €", content, StringComparison.Ordinal);
        Assert.Contains("1.650,00 €", content, StringComparison.Ordinal);
        Assert.Contains("Resumen mensual", content, StringComparison.Ordinal);
        Assert.Contains("Enero 2027", content, StringComparison.Ordinal);
        Assert.Contains("Marzo 2027", content, StringComparison.Ordinal);

        // En pantalla: filtros, boton de imprimir y cabecera del sitio.
        Assert.True(await page.Locator(".filters").IsVisibleAsync());
        Assert.True(await page.Locator("#print-report").IsVisibleAsync());
        Assert.True(await page.Locator(".site-header").IsVisibleAsync());
        Assert.False(await page.Locator(".statement-month__details table").First.IsVisibleAsync());

        // En impresion: se ocultan la cabecera, el menu y los filtros, y el
        // detalle de cada mes queda abierto.
        await page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
        await page.WaitForFunctionAsync(
            "() => getComputedStyle(document.querySelector('.site-header')).display === 'none'");

        Assert.False(await page.Locator(".site-header").IsVisibleAsync());
        Assert.False(await page.Locator(".filters").IsVisibleAsync());
        Assert.False(await page.Locator("#print-report").IsVisibleAsync());
        Assert.True(await page.Locator(".report-header").IsVisibleAsync());
        Assert.True(await page.Locator(".statement-month__details table").First.IsVisibleAsync());
    }

    private static async Task<int> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();

        var members = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var treasurer = new Member
        {
            MemberNumber = 99,
            FirstName = "Joana",
            LastName = "Tresorera Exemple",
            Email = "tresorera.estat@example.org",
            JoinedOn = new DateOnly(2026, 1, 1),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
            UpdatedAtUtc = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        members.Members.Add(treasurer);
        await members.SaveChangesAsync();
        members.MemberRoles.Add(new MemberRole
        {
            MemberId = treasurer.Id,
            Role = AppRole.Treasurer,
        });

        var account = new BankAccount
        {
            DisplayName = "Cuenta principal",
            Iban = "ES0000000000000000000099",
            ParserKey = "caixabank",
            CreatedAtUtc = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        members.BankAccounts.Add(account);
        await members.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments-inventats.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        members.BankStatementImports.Add(import);
        await members.SaveChangesAsync();

        AddTransaction(members, account.Id, import.Id, new DateOnly(2027, 1, 10), -50, 1450);
        AddTransaction(members, account.Id, import.Id, new DateOnly(2027, 2, 10), 100, 1550);
        AddTransaction(members, account.Id, import.Id, new DateOnly(2027, 3, 15), -30, 1520);

        var cash = new CashAccount
        {
            Name = "Caja",
            OpeningBalance = 100,
            OpeningDate = new DateOnly(2027, 1, 1),
            IsActive = true,
        };
        members.CashAccounts.Add(cash);
        await members.SaveChangesAsync();
        members.CashEntries.Add(new CashEntry
        {
            CashAccountId = cash.Id,
            Date = new DateOnly(2027, 1, 20),
            Description = "Venta de camisetas",
            Amount = 50,
            CreatedAtUtc = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc),
        });
        members.CashEntries.Add(new CashEntry
        {
            CashAccountId = cash.Id,
            Date = new DateOnly(2027, 2, 5),
            Description = "Gasolina",
            Amount = -20,
            CreatedAtUtc = new DateTime(2027, 2, 5, 12, 0, 0, DateTimeKind.Utc),
        });

        await members.SaveChangesAsync();
        return treasurer.Id;
    }

    private static void AddTransaction(
        AsociaDbContext db,
        int accountId,
        int importId,
        DateOnly date,
        decimal amount,
        decimal balance)
    {
        db.BankTransactions.Add(new BankTransaction
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = date,
            ValueDate = date,
            Movement = amount > 0 ? "INGRES" : "REBUT",
            Details = "CONCEPTE INVENTAT",
            Amount = amount,
            Balance = balance,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        });
    }
}
