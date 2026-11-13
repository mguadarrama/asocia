using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Banking.Reconcile;

// Tarea 035: la pantalla de emparejar son tarjetas. El botón «Confirmar»
// funciona con htmx (sin recargar), «Otro socio» abre el buscador y
// «Asignar» confirma, y a 390 px no hay scroll horizontal.
public sealed class ReconcileStylingTests(ITestOutputHelper output) : IAsyncLifetime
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

    // El botón grande «Confirmar» aplica la sugerencia con htmx: la tarjeta
    // cambia a la tira verde sin recargar, y la casilla de recordar el
    // ordenante viaja en la petición.
    [Fact]
    public async Task Confirm_WithHtmx_KeepsUrl_AndShowsDone()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Confirm_WithHtmx_KeepsUrl_AndShowsDone));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var card = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await card.GetByText("Muy probable").First.WaitForAsync();

        var urlBefore = page.Url;
        var requestTask = page.WaitForRequestAsync(r =>
            r.Method == "POST" && r.Url.Contains("handler=Confirm", StringComparison.Ordinal));
        await card.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true }).ClickAsync();

        var request = await requestTask;
        Assert.Contains("learnAlias=true", request.PostData, StringComparison.Ordinal);

        await card.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Deshacer" }).WaitForAsync();
        Assert.Equal(urlBefore, page.Url);

        var content = await page.ContentAsync();
        Assert.Contains("Asignado a Marta Puig Soler", content, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // «Otro socio» abre el buscador dentro de la tarjeta, la búsqueda filtra
    // sin recargar y «Asignar» confirma también con htmx.
    [Fact]
    public async Task OtherMember_Search_AndAssign_Work_WithHtmx()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(OtherMember_Search_AndAssign_Work_WithHtmx));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        var card = page.Locator("article", new PageLocatorOptions { HasText = "MARTA PUIG SOLER" });
        await card.GetByText("Marta Puig Soler").First.WaitForAsync();

        var urlBefore = page.Url;
        await card.GetByText("Otro socio", new LocatorGetByTextOptions { Exact = true }).ClickAsync();
        await card.GetByLabel("Buscar socio").FillAsync("Laia");
        await card.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Buscar socio", Exact = true }).ClickAsync();

        await card.GetByText("Laia Font Casals").First.WaitForAsync();
        Assert.Equal(urlBefore, page.Url);

        await card.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Asignar", Exact = true }).ClickAsync();
        // La tarjeta ya no menciona a Marta: se busca la tira verde en la página.
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Deshacer" }).WaitForAsync();
        Assert.Equal(urlBefore, page.Url);

        var content = await page.ContentAsync();
        Assert.Contains("Asignado a Laia Font Casals", content, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    // En un móvil de 390 px la página de emparejar no desborda a lo ancho.
    [Fact]
    public async Task Reconcile_At390px_HasNoHorizontalScroll()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Reconcile_At390px_HasNoHorizontalScroll));
        await Login.LoginAsAsync(page, _treasurerId);

        await GenerateDebtsAsync(page);
        await ImportStatementAsync(page);

        await page.GotoAsync($"{_baseUrl}Banking/Reconcile");
        await page.Locator("article").First.WaitForAsync();

        var overflow = await page.EvaluateAsync<int>(
            "document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"La página desborda {overflow}px a 390px de ancho.");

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
