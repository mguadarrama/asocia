using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Banking.Reconcile;

// Flujo mensual: asignar la cuota a un socio, importar el extracto
// inventado, confirmar un ingreso y ver el mes pagado.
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

    // La tesorera asigna la cuota mensual a la socia, importa el extracto,
    // confirma un ingreso con htmx (la fila cambia sin recargar) y el mes
    // queda pagado.
    [Fact]
    public async Task Treasurer_AssignsFee_Imports_Confirms_SeesMonthPaid()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Treasurer_AssignsFee_Imports_Confirms_SeesMonthPaid));
        await Login.LoginAsAsync(page, _treasurerId);

        await AssignFeeAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var row = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await row.GetByText("Marta Puig Soler").First.WaitForAsync();

        var urlBefore = page.Url;
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true }).ClickAsync();
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Deshacer" }).WaitForAsync();
        Assert.Equal(urlBefore, page.Url);

        var content = await page.ContentAsync();
        Assert.Contains("Asignado a Marta Puig Soler · enero 2027", content, StringComparison.Ordinal);

        await page.GotoAsync($"{_baseUrl}Fees/Charges/ByMember?memberId={_martaId}");
        Assert.Contains("Pagada", await page.ContentAsync(), StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // Con JavaScript desactivado, la confirmación sigue funcionando con un
    // POST normal (la fila desaparece de pendientes).
    [Fact]
    public async Task Confirm_WithoutJavaScript_Redirects_AndPaysMonth()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            JavaScriptEnabled = false,
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Confirm_WithoutJavaScript_Redirects_AndPaysMonth));
        await Login.LoginAsAsync(page, _treasurerId);

        await AssignFeeAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var row = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await row.GetByText("Marta Puig Soler").First.WaitForAsync();

        // La tesorera elige otro mes: diciembre de 2026.
        await row.GetByLabel("Mes").SelectOptionAsync("2026-12-01");
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true }).ClickAsync();

        await page.WaitForURLAsync("**/Banking/Reconcile**");
        Assert.Equal(0, await page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" }).CountAsync());

        var content = await page.ContentAsync();
        Assert.DoesNotContain("MARTA PUIG SOLER", content, StringComparison.Ordinal);

        await page.GotoAsync($"{_baseUrl}Fees/Charges/ByMember?memberId={_martaId}");
        var byMember = await page.ContentAsync();
        Assert.Contains("Diciembre 2026", byMember, StringComparison.Ordinal);
        Assert.Contains("Pagada", byMember, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // Sin JavaScript, «Otro socio» funciona con un GET (buscar socia y
    // confirmar con su mes).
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

        await AssignFeeAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        // El extracto trae «QUOTA 2027 SOCI 112» dos veces: se usa la primera.
        var row = page.Locator("article", new PageLocatorOptions { HasText = "QUOTA 2027 SOCI 112" }).First;
        await row.GetByText("Sin sugerencia").First.WaitForAsync();

        // Sin sugerencia el buscador ya viene abierto (sin botón «Otro socio»).
        Assert.Equal(0, await row.GetByText("Otro socio", new LocatorGetByTextOptions { Exact = true }).CountAsync());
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

    // La cuota mensual se asigna en la ficha del socio.
    private async Task AssignFeeAsync(IPage page)
    {
        await page.GotoAsync($"{_baseUrl}Members/Edit/{_martaId}");
        await page.GetByLabel("Cuota mensual").SelectOptionAsync(_feeTypeId.ToString());
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }).WaitForAsync();
        Assert.Contains("Cuota mensual", await page.ContentAsync(), StringComparison.Ordinal);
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
        db.Members.AddRange(treasurer, marta);

        var feeType = new FeeType
        {
            Name = "Cuota mensual",
            Kind = FeeKind.Periodic,
            Period = FeePeriod.Monthly,
            DefaultAmount = 60,
            IsActive = true,
            DueDay = 10,
            EarlyPaymentDays = 5,
        };
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        db.MemberRoles.Add(new MemberRole { MemberId = treasurer.Id, Role = AppRole.Treasurer });
        db.MemberRoles.Add(new MemberRole { MemberId = treasurer.Id, Role = AppRole.Secretary });
        await db.SaveChangesAsync();

        return (treasurer.Id, marta.Id, feeType.Id);
    }
}
