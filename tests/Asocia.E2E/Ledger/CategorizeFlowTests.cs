using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Ledger;

// Criterio E2E de la tarea 100: crear una categoria, clasificar un gasto
// recordando la regla, importar otro extracto inventado con el mismo texto,
// ver la sugerencia y aplicarla en masa.
[Collection("LedgerE2E")]
public sealed class CategorizeFlowTests(ITestOutputHelper output) : IAsyncLifetime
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

        _treasurerId = await SeedTreasurerAsync(_factory.Services);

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
    public async Task Treasurer_CreatesCategory_ClassifiesAndAppliesSuggestion()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Treasurer_CreatesCategory_ClassifiesAndAppliesSuggestion));
        await Login.LoginAsAsync(page, _treasurerId);

        await CreateCategoryAsync(page);
        await ImportStatementAsync(page, "caixabank-sample.xls", "15 nuevos, 0 duplicados");

        // Clasifica el gasto de seguros y aprende solo el Moviment: la
        // proxima vez el mismo tipo de movimiento se reconocera.
        await page.GotoAsync($"{_baseUrl}Ledger/Classify");
        var card = page.Locator("article", new PageLocatorOptions { HasText = "ASSEGURANÇA LOCAL" });
        await card.GetByText("ASSEGURANÇA LOCAL").First.WaitForAsync();
        await card.Locator("select[name='categoryId']")
            .SelectOptionAsync(new SelectOptionValue { Label = "Gastos bancarios" });
        await card.GetByText("Más opciones").ClickAsync();
        await card.Locator("input[value='MovementOnly']").CheckAsync();
        await card.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Clasificar", Exact = true }).ClickAsync();

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Deshacer" }).WaitForAsync();
        Assert.Contains("Clasificado como Gastos bancarios", await page.ContentAsync(), StringComparison.Ordinal);

        // Segundo extracto inventado: 7 filas se solapan y 8 son nuevas. Una
        // de las nuevas repite el Moviment «REBUT».
        await ImportStatementAsync(page, "caixabank-sample-overlap.xls", "8 nuevos, 7 duplicados");

        await page.GotoAsync($"{_baseUrl}Ledger/Classify");
        var suggested = page.Locator("article", new PageLocatorOptions { HasText = "ASSEGURANÇA PARCELA" });
        await suggested.GetByText("Sugerida por regla").WaitForAsync();
        Assert.Contains("Gastos bancarios", await suggested.InnerTextAsync(), StringComparison.Ordinal);

        // La regla de Moviment casa con los seis gastos «REBUT» pendientes.
        page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await page.GetByRole(
            AriaRole.Button,
            new PageGetByRoleOptions { Name = "Aplicar todas las sugerencias", Exact = false }).ClickAsync();
        await page.GetByText("Se han clasificado 6 movimientos.").WaitForAsync();
        Assert.Equal(
            0,
            await page.Locator("article", new PageLocatorOptions { HasText = "ASSEGURANÇA PARCELA" }).CountAsync());

        await page.GotoAsync($"{_baseUrl}Ledger/Movements?year=2027");
        var movements = await page.ContentAsync();
        Assert.Contains("ASSEGURANÇA PARCELA", movements, StringComparison.Ordinal);
        Assert.Contains("Gastos bancarios", movements, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    private async Task CreateCategoryAsync(IPage page)
    {
        await page.GotoAsync($"{_baseUrl}Ledger/Categories");
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Nueva categoría" }).ClickAsync();
        await page.GetByLabel("Nombre").FillAsync("Gastos bancarios");
        await page.GetByLabel("Tipo").SelectOptionAsync("Expense");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Categorías" }).WaitForAsync();
        Assert.Contains("Gastos bancarios", await page.ContentAsync(), StringComparison.Ordinal);
    }

    private async Task ImportStatementAsync(IPage page, string fileName, string expectedHeading)
    {
        await page.GotoAsync($"{_baseUrl}Banking/Import");
        await page.GetByLabel("Fichero").SetInputFilesAsync(FixturePath(fileName));
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Importar" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = expectedHeading }).WaitForAsync();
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

    private static async Task<int> SeedTreasurerAsync(IServiceProvider services)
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
            JoinedOn = new DateOnly(2027, 1, 10),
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
