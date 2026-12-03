using System.Globalization;
using System.Text.RegularExpressions;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Ledger;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Shared;

// Tarea 049: Inicio como panel. El tesorero ve las cuatro cifras grandes,
// los ultimos movimientos y las tareas; la Junta sin tesoreria solo el
// saludo y el estado de cuentas; un socio normal, el saludo. Ademas, la
// tipografia se sirve desde la propia web (nada de Google Fonts).
public sealed class HomePanelTests : IDisposable
{
    private static readonly CultureInfo Spanish = new("es");

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Treasurer_SeesFourTiles_WithBankCashAndPendingCounts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        await SeedTreasuryDataAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");
        var tiles = Element(html, "section", "tiles");

        // Dos cuentas: 1.500,50 el 10/03 y 250,25 el 31/03.
        Assert.Contains("Saldo del banco", tiles, StringComparison.Ordinal);
        Assert.Contains(Money(1750.75m), tiles, StringComparison.Ordinal);
        Assert.Contains("Último extracto: 31/03/2027", tiles, StringComparison.Ordinal);

        Assert.Contains("Saldo de caja", tiles, StringComparison.Ordinal);
        Assert.Contains(Money(80m), tiles, StringComparison.Ordinal);

        Assert.Contains("Ingresos por revisar", tiles, StringComparison.Ordinal);
        Assert.Contains("Gastos sin clasificar", tiles, StringComparison.Ordinal);

        // Cada cifra lleva a su pagina y las dos pendientes, al fondo suave.
        var hrefs = Regex.Matches(tiles, "href=\"(?<href>[^\"]*)\"")
            .Select(m => m.Groups["href"].Value)
            .ToList();
        Assert.True(hrefs.Contains("/Banking"), $"[{string.Join(" | ", hrefs)}]");
        Assert.Contains("href=\"/Ledger/Cash\"", tiles, StringComparison.Ordinal);
        Assert.Contains("href=\"/Banking/Reconcile\"", tiles, StringComparison.Ordinal);
        Assert.Contains("href=\"/Ledger/Classify\"", tiles, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(tiles, "tile--pending").Count);

        // 2 ingresos pendientes y 3 gastos sin clasificar.
        Assert.Matches(new Regex("Ingresos por revisar.*?>2<", RegexOptions.Singleline), tiles);
        Assert.Matches(new Regex("Gastos sin clasificar.*?>3<", RegexOptions.Singleline), tiles);
    }

    [Fact]
    public async Task BankBalance_UsesTheChainClosing_WhenSameDayIdsAreReversed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Buk(2027, 3, 30),
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        // El extracto llega del mas reciente al mas antiguo, asi que los Id van
        // al reves del dia real: +10 (1.010) cierra con -5 (1.005) y este con
        // +20 (1.025). El saldo tiene que salir de la cadena, no del Id mayor.
        db.BankTransactions.AddRange(
            Transaction(account.Id, import.Id, new DateOnly(2027, 3, 30), 20m, 1025m,
                "TERCER MOVIMENT", BankTransactionStatus.Unreviewed),
            Transaction(account.Id, import.Id, new DateOnly(2027, 3, 30), -5m, 1005m,
                "SEGON MOVIMENT", BankTransactionStatus.Unreviewed),
            Transaction(account.Id, import.Id, new DateOnly(2027, 3, 30), 10m, 1010m,
                "PRIMER MOVIMENT", BankTransactionStatus.Unreviewed));
        await db.SaveChangesAsync();

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");
        var tiles = Element(html, "section", "tiles");

        Assert.Contains(Money(1025m), tiles, StringComparison.Ordinal);
        Assert.DoesNotContain(Money(1010m), tiles, StringComparison.Ordinal);
        Assert.Contains("Último extracto: 30/03/2027", tiles, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LatestMovements_ShowFiveAtMost_WithTheAssignedPill()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        await SeedTreasuryDataAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");

        Assert.Contains("Últimos movimientos", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Banking\"", html, StringComparison.Ordinal);
        Assert.Contains("Ver todos", html, StringComparison.Ordinal);

        var table = Element(html, "table", "home-latest");
        var rows = Regex.Matches(table, "<tr[^>]*>", RegexOptions.Singleline).Count - 1; // sin cabecera
        Assert.Equal(5, rows);

        // Los cinco mas recientes: MOV 07 (nuevo) entra y MOV 01 (viejo) no.
        Assert.Contains("MOV 07", table, StringComparison.Ordinal);
        Assert.DoesNotContain("MOV 01", table, StringComparison.Ordinal);

        // «Asignado a» con sus etiquetas de estado.
        Assert.Contains("class=\"pill ok\"", table, StringComparison.Ordinal);
        Assert.Contains("class=\"pill info\"", table, StringComparison.Ordinal);
        Assert.Contains("class=\"pill warn\"", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tasks_ShowUpToDate_WhenNothingIsPending()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");

        var tasks = Element(html, "ul", "tasks");
        Assert.Contains("Revisar ingresos", tasks, StringComparison.Ordinal);
        Assert.Contains("Clasificar movimientos", tasks, StringComparison.Ordinal);
        Assert.Contains("Quién debe qué", tasks, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Matches(tasks, ">Al día<").Count);
        Assert.DoesNotContain("class=\"button", tasks, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoardWithoutTreasury_SeesGreetingAndStatementOnly()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretari@example.org", number: 2,
            roles: AppRole.Secretary);

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Index");

        Assert.Contains("Hola, Marta", html, StringComparison.Ordinal);
        Assert.Contains("Estado de cuentas", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Saldo del banco", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Saldo de caja", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Últimos movimientos", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Ingresos por revisar", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MemberWithoutRoles_SeesGreetingAndWelcome()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 3);

        var html = await MembersTestHelper.GetStringAsync(client, memberId, "/Index");

        Assert.Contains("Hola, Marta", html, StringComparison.Ordinal);
        Assert.Contains("Asocia ayuda a las asociaciones sin ánimo de lucro", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Saldo del banco", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Estado de cuentas", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fonts_AreServedFromTheApp_AndPagesDoNotLoadGoogleFonts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();

        foreach (var file in new[]
        {
            "outfit-latin-wght-normal.woff2",
            "outfit-latin-ext-wght-normal.woff2",
        })
        {
            var font = await client.GetAsync($"/fonts/outfit/{file}");
            Assert.True(font.IsSuccessStatusCode, $"{file} devolvio {(int)font.StatusCode}");
            Assert.Equal("font/woff2", font.Content.Headers.ContentType?.MediaType);
        }

        var css = await client.GetStringAsync("/css/site.css");
        Assert.Contains("/fonts/outfit/", css, StringComparison.Ordinal);
        Assert.DoesNotContain("fonts.googleapis", css, StringComparison.Ordinal);
        Assert.DoesNotContain("fonts.gstatic", css, StringComparison.Ordinal);
        Assert.DoesNotContain("cdn.", css, StringComparison.Ordinal);

        var page = await client.GetAsync("/Index");
        var html = await page.Content.ReadAsStringAsync();
        Assert.DoesNotContain("fonts.googleapis", html, StringComparison.Ordinal);
        Assert.DoesNotContain("fonts.gstatic", html, StringComparison.Ordinal);

        // La CSP de las paginas no puede abrir la tipografia a terceros.
        if (page.Headers.TryGetValues("Content-Security-Policy", out var policies))
        {
            var csp = string.Join("; ", policies);
            Assert.DoesNotContain("fonts.googleapis", csp, StringComparison.Ordinal);
            Assert.DoesNotContain("fonts.gstatic", csp, StringComparison.Ordinal);
        }
    }

    private static async Task<int> SeedTreasurerAsync(IServiceProvider services) =>
        await MembersTestHelper.SeedMemberAsync(
            services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);

    // Dos cuentas con su ultimo Balance, una caja, siete movimientos (cinco
    // mas recientes para el panel), dos ingresos pendientes, tres gastos sin
    // clasificar y un socio con una cuota vencida.
    private static async Task SeedTreasuryDataAsync(IServiceProvider services)
    {
        await CashTestHelper.SeedCashAccountAsync(services, openingBalance: 80m);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(services, name: "Mantenimiento");

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var main = TestData.BankAccount("Cuenta principal", "ES0000000000000000000001");
        var second = TestData.BankAccount("Cuenta secundaria", "ES0000000000000000000002");
        db.BankAccounts.AddRange(main, second);
        await db.SaveChangesAsync();

        var mainImport = new BankStatementImport
        {
            BankAccountId = main.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Buk(2027, 3, 31),
        };
        var secondImport = new BankStatementImport
        {
            BankAccountId = second.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Buk(2027, 3, 31),
        };
        db.BankStatementImports.AddRange(mainImport, secondImport);
        await db.SaveChangesAsync();

        // Cuenta principal: su ultimo movimiento es el de 10/03 (1.500,50).
        db.BankTransactions.AddRange(
            Transaction(main.Id, mainImport.Id, new DateOnly(2027, 3, 5), -8m, 990m,
                "MOV 06", BankTransactionStatus.Unreviewed),
            Transaction(main.Id, mainImport.Id, new DateOnly(2027, 3, 10), -15m, 1500.50m,
                "MOV 01", BankTransactionStatus.Unreviewed));

        // Cuenta secundaria: el ultimo movimiento es el mas reciente (31/03,
        // 250,25). Los cinco ultimos del panel salen de aqui y de la principal.
        db.BankTransactions.AddRange(
            Transaction(second.Id, secondImport.Id, new DateOnly(2027, 3, 12), 20m, 300m,
                "MOV 02", BankTransactionStatus.Unreviewed),
            Transaction(second.Id, secondImport.Id, new DateOnly(2027, 3, 15), 30m, 330m,
                "MOV 03", BankTransactionStatus.Unreviewed),
            Transaction(second.Id, secondImport.Id, new DateOnly(2027, 3, 18), -25m, 305m,
                "MOV 04", BankTransactionStatus.Categorized, categoryId),
            Transaction(second.Id, secondImport.Id, new DateOnly(2027, 3, 20), 15m, 320m,
                "MOV 05", BankTransactionStatus.NotAFee),
            Transaction(second.Id, secondImport.Id, new DateOnly(2027, 3, 31), 10m, 250.25m,
                "MOV 07", BankTransactionStatus.Matched));
        await db.SaveChangesAsync();

        // 2 ingresos pendientes (MOV 02 y MOV 03) y 3 gastos sin clasificar
        // (MOV 06, MOV 01 y MOV 05, que es «no es cuota»).
        var feeType = TestData.FeeType();
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var debtor = TestData.Member(firstName: "Sebastià", lastName: "Puig Soler");
        db.Members.Add(debtor);
        await db.SaveChangesAsync();

        db.FeeCharges.Add(TestData.FeeCharge(
            debtor.Id, feeType.Id, amount: 30m, dueDate: new DateOnly(2027, 3, 1)));
        await db.SaveChangesAsync();
    }

    private static BankTransaction Transaction(
        int accountId,
        int importId,
        DateOnly date,
        decimal amount,
        decimal balance,
        string details,
        BankTransactionStatus status,
        int? categoryId = null) =>
        new()
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = date,
            ValueDate = date,
            Movement = "TRANSFERÈNCIA",
            Details = details,
            Amount = amount,
            Balance = balance,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = status,
            CategoryId = categoryId,
        };

    private static DateTime Buk(int year, int month, int day) =>
        new(year, month, day, 12, 0, 0, DateTimeKind.Utc);

    // Fragmento de una seccion o tabla del HTML, para mirar solo lo que pinta
    // el panel y no lo que repite el menu.
    private static string Element(string html, string tag, string cssClass)
    {
        var match = Regex.Match(
            html,
            $"<{tag}[^>]*class=\"{Regex.Escape(cssClass)}\"[^>]*>.*?</{tag}>",
            RegexOptions.Singleline);

        Assert.True(match.Success, $"No se encontro <{tag} class=\"{cssClass}\"> en el HTML.");
        return match.Value;
    }

    private static string Money(decimal value) => value.ToString("N2", Spanish) + " €";
}
