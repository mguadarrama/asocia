using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Banking.Reconcile;

// Criterios 9 y 10 de la tarea 032: flujo completo en el navegador (importar,
// generar deudas, revisar, confirmar con htmx y ver la deuda pagada) y lo
// mismo con JavaScript desactivado.
public sealed class ReconcileFlowTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _treasurerId;
    private int _martaId;
    private int _feeTypeId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

        (_treasurerId, _martaId, _feeTypeId) = await SeedAsync(_factory.Services);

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

    // Criterio 9: importar, generar deudas, revisar, confirmar con htmx (la
    // fila cambia sin recargar) y ver la deuda pagada en «Quién debe qué».
    [Fact]
    public async Task Treasurer_ImportsGeneratesConfirms_SeesDebtPaid()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Treasurer_ImportsGeneratesConfirms_SeesDebtPaid));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var row = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await row.GetByText("Marta Puig Soler").First.WaitForAsync();

        var urlBefore = page.Url;
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true }).ClickAsync();
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Deshacer" }).WaitForAsync();
        Assert.Equal(urlBefore, page.Url);

        var content = await page.ContentAsync();
        Assert.Contains("Asignado a Marta Puig Soler", content, StringComparison.Ordinal);
        Assert.Contains("QUOTA 2027 SOCI 112", content, StringComparison.Ordinal);

        await page.GotoAsync($"{_baseUrl}Fees/Charges/ByMember?memberId={_martaId}");
        Assert.Contains("Pagada", await page.ContentAsync(), StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // Criterio 10: con JavaScript desactivado, la confirmación sigue
    // funcionando con un POST normal (la fila desaparece de pendientes).
    [Fact]
    public async Task Confirm_WithoutJavaScript_Redirects_AndPaysDebt()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            JavaScriptEnabled = false,
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Confirm_WithoutJavaScript_Redirects_AndPaysDebt));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var row = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await row.GetByText("Marta Puig Soler").First.WaitForAsync();
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true }).ClickAsync();

        await page.WaitForURLAsync("**/Banking/Reconcile**");
        Assert.Equal(0, await page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" }).CountAsync());

        await page.GotoAsync($"{_baseUrl}Fees/Charges/ByMember?memberId={_martaId}");
        Assert.Contains("Pagada", await page.ContentAsync(), StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // Punto 7 de la revisión: sin JavaScript, «Asignar a mano» funciona con
    // un GET (buscar socia, marcar su deuda y confirmar).
    [Fact]
    public async Task AssignManually_WithoutJavaScript_SearchesAndConfirms()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            JavaScriptEnabled = false,
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(AssignManually_WithoutJavaScript_SearchesAndConfirms));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        // El extracto trae «QUOTA 2027 SOCI 112» dos veces: se usa la primera.
        var row = page.Locator("article", new PageLocatorOptions { HasText = "QUOTA 2027 SOCI 112" }).First;
        await row.GetByText("Sin sugerencia").First.WaitForAsync();

        // Sin sugerencia el buscador «Otro socio» ya viene abierto.
        await row.GetByLabel("Buscar socio").FillAsync("Marta");
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Buscar socio", Exact = true }).ClickAsync();

        await page.WaitForURLAsync("**/Banking/Reconcile**handler=SearchMembers**");
        var searched = page.Locator("article", new PageLocatorOptions { HasText = "QUOTA 2027 SOCI 112" }).First;
        await searched.GetByText("Marta Puig Soler").First.WaitForAsync();
        await searched.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Asignar", Exact = true }).ClickAsync();

        await page.WaitForURLAsync("**/Banking/Reconcile?**");
        // Había dos filas iguales y se confirmó la primera: queda una.
        Assert.Equal(1, await page.Locator("article", new PageLocatorOptions { HasText = "QUOTA 2027 SOCI 112" }).CountAsync());

        await page.GotoAsync($"{_baseUrl}Fees/Charges/ByMember?memberId={_martaId}");
        Assert.Contains("Pagada", await page.ContentAsync(), StringComparison.Ordinal);

        trace.MarkPassed();
    }

    private async Task GenerateDebtsAsync(IPage page)
    {
        await page.GotoAsync($"{_baseUrl}Fees/Charges/Generate");
        await page.GetByLabel("Tipo de cuota").SelectOptionAsync(_feeTypeId.ToString());
        await page.GetByLabel("Año").FillAsync("2027");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Ver periodos" }).ClickAsync();
        await page.Locator("ul li a").First.ClickAsync();
        await page.GetByLabel("Importe").FillAsync("60,00");
        await page.GetByLabel("Concepto").FillAsync("Cuota anual 2027");
        await page.GetByLabel("Vencimiento").FillAsync("2027-03-31");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Generar deudas" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Deudas", Exact = true }).WaitForAsync();
    }

    private async Task ImportStatementAsync(IPage page)
    {
        await page.GotoAsync($"{_baseUrl}Banking/Import");
        await page.GetByLabel("Fichero").SetInputFilesAsync(FixturePath("caixabank-sample.xls"));
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Importar" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "15 nuevos, 0 duplicados" }).WaitForAsync();
    }

    private static string FixturePath(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Asocia.slnx")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("No se encontro la raiz del repositorio (Asocia.slnx).");
        }

        return Path.Combine(dir.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", name);
    }

    private static async Task<(int TreasurerId, int MartaId, int FeeTypeId)> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

        var treasurer = new Member
        {
            MemberNumber = 99,
            FirstName = "Joana",
            LastName = "Tresorera Exemple",
            Email = "tresorera@example.org",
            JoinedOn = new DateOnly(2026, 12, 1),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        var marta = new Member
        {
            MemberNumber = 5,
            FirstName = "Marta",
            LastName = "Puig Soler",
            Email = "marta@example.org",
            JoinedOn = new DateOnly(2026, 12, 1),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        var laia = new Member
        {
            MemberNumber = 6,
            FirstName = "Laia",
            LastName = "Font Casals",
            Email = "laia@example.org",
            JoinedOn = new DateOnly(2026, 12, 1),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.AddRange(treasurer, marta, laia);

        var feeType = new FeeType
        {
            Name = "Cuota anual",
            Kind = FeeKind.Periodic,
            Period = FeePeriod.Annual,
            DefaultAmount = 60,
            IsActive = true,
        };
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        db.MemberRoles.Add(new MemberRole { MemberId = treasurer.Id, Role = AppRole.Treasurer });
        await db.SaveChangesAsync();

        return (treasurer.Id, marta.Id, feeType.Id);
    }
}
