using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Banking.Index;

// Tarea 045: la tabla de movimientos y su barra de filtros caben en un movil
// de 390 px, y los filtros de fecha viven en «Mas filtros», que se abre solo
// cuando hay alguna fecha puesta.
public sealed class MovementsMobileTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _treasurerId;
    private int _accountId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        _treasurerId = await AddTreasurerAsync(_factory.Services);

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();

        var page = await _browser.NewPageAsync();
        await Login.LoginAsAsync(page, _treasurerId);
        await ImportStatementAsync(page);
        _accountId = await SingleAccountIdAsync(_factory.Services);
        await page.CloseAsync();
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
    public async Task Movements_At390px_HaveNoHorizontalScroll()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Movements_At390px_HaveNoHorizontalScroll));
        await Login.LoginAsAsync(page, _treasurerId);

        await page.GotoAsync($"{_baseUrl}Banking?accountId={_accountId}");
        await page.GetByText("QUOTA 2027 SOCI 112").First.WaitForAsync();

        // Las etiquetas siguen asociadas a sus campos, aunque sean compactas.
        await page.GetByLabel("Cuenta").WaitForAsync();
        await page.GetByLabel("Buscar").WaitForAsync();
        await page.GetByText("Más filtros").WaitForAsync();

        var overflow = await page.EvaluateAsync<int>(
            "document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"La pagina desborda {overflow}px a 390px de ancho.");

        trace.MarkPassed();
    }

    [Fact]
    public async Task MoreFilters_OpenOnlyWhenADateIsSet()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(MoreFilters_OpenOnlyWhenADateIsSet));
        await Login.LoginAsAsync(page, _treasurerId);

        await page.GotoAsync($"{_baseUrl}Banking?accountId={_accountId}");
        var details = page.Locator("details.filters__more");
        await details.WaitForAsync();
        Assert.Null(await details.GetAttributeAsync("open"));

        await page.GotoAsync($"{_baseUrl}Banking?accountId={_accountId}&from=2027-02-01");
        await details.WaitForAsync();
        Assert.NotNull(await details.GetAttributeAsync("open"));
        Assert.Equal("01/02/2027", await page.GetByLabel("Desde").InputValueAsync());

        trace.MarkPassed();
    }

    // Tarea 047: las fechas de los filtros se escriben dd/mm/aaaa y el
    // formulario GET las envia de una forma que el binder entiende.
    [Fact]
    public async Task DateFilters_WrittenAsDayMonthYear_FilterTheMovements()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(DateFilters_WrittenAsDayMonthYear_FilterTheMovements));
        await Login.LoginAsAsync(page, _treasurerId);

        await page.GotoAsync($"{_baseUrl}Banking?accountId={_accountId}");
        await page.GetByText("Más filtros").ClickAsync();
        await page.GetByLabel("Desde").FillAsync("01/02/2027");
        await page.GetByLabel("Hasta").FillAsync("10/02/2027");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Filtrar" }).ClickAsync();

        await page.GetByText("MANTENIMENT LOCAL").First.WaitForAsync();
        var filtered = await page.ContentAsync();
        Assert.Contains("FACTURA LLUM", filtered);
        Assert.DoesNotContain("QUOTA 2027 SOCI 112", filtered);
        Assert.DoesNotContain("JOAN SERRA VILA", filtered);

        // El campo sigue mostrando dd/mm/aaaa aunque la URL lleve la fecha.
        Assert.Equal("01/02/2027", await page.GetByLabel("Desde").InputValueAsync());
        Assert.Equal("10/02/2027", await page.GetByLabel("Hasta").InputValueAsync());

        trace.MarkPassed();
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

    private static async Task<int> AddTreasurerAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);
        var member = new Member
        {
            MemberNumber = 1001,
            FirstName = "Joana",
            LastName = "Tresorera Exemple",
            Email = "tresorera@example.org",
            JoinedOn = new DateOnly(2026, 12, 1),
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

    private static async Task<int> SingleAccountIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankAccounts.Select(a => a.Id).SingleAsync();
    }
}
