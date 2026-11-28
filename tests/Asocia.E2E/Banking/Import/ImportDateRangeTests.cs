using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Banking.Import;

// Tarea 046: el tesorero importa el extracto inventado entre dos fechas y ve
// los dos avisos (los movimientos anteriores al desde y los posteriores al
// hasta no se han importado).
public sealed class ImportDateRangeTests(ITestOutputHelper output) : IAsyncLifetime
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

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

        _treasurerId = await AddTreasurerAsync(_factory.Services);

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
    public async Task Treasurer_UploadsStatementWithDateRange_SeesBothNotices()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Treasurer_UploadsStatementWithDateRange_SeesBothNotices));
        await Login.LoginAsAsync(page, _treasurerId);
        await page.GotoAsync($"{_baseUrl}Banking/Import");

        await page.GetByLabel("Fichero").SetInputFilesAsync(FixturePath("caixabank-sample.xls"));
        await page.GetByLabel("Importar solo movimientos desde").FillAsync("01/02/2027");
        await page.GetByLabel("Importar solo movimientos hasta").FillAsync("15/02/2027");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Importar" }).ClickAsync();

        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "5 nuevos, 0 duplicados" }).WaitForAsync();
        var result = await page.ContentAsync();
        Assert.Contains("5 nuevos, 0 duplicados", result);
        Assert.Contains("5 movimientos anteriores al", result);
        Assert.Contains("5 movimientos posteriores al", result);

        await page.GotoAsync($"{_baseUrl}Banking/Imports");
        var history = await page.ContentAsync();
        Assert.Contains("Omitidos (anteriores)", history);
        Assert.Contains("Omitidos (posteriores)", history);

        trace.MarkPassed();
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
            FirstName = "Joan",
            LastName = "Tresorer Exemple",
            Email = "tresorer@example.org",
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
