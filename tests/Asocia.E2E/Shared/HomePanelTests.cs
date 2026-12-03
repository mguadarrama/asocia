using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Shared;

// Tarea 049: Inicio como panel con el estilo «Natura». En un movil de 390 px
// no hay scroll horizontal y la cabecera es la banda verde de la marca.
public sealed class HomePanelTests(ITestOutputHelper output) : IAsyncLifetime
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
    public async Task Home_At390px_HasNoHorizontalScroll_AndTheGreenHeader()
    {
        await using var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
        });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Home_At390px_HasNoHorizontalScroll_AndTheGreenHeader));
        await Login.LoginAsAsync(page, _treasurerId);

        await page.GotoAsync(_baseUrl + "Index");

        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Hola, Joana" }))
            .ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Saldo del banco")).ToBeVisibleAsync();

        var overflow = await page.EvaluateAsync<int>(
            "document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"Inicio desborda {overflow}px a 390px de ancho.");

        var background = await page.Locator(".site-header")
            .EvaluateAsync<string>("el => getComputedStyle(el).backgroundColor");
        Assert.Equal("rgb(23, 63, 44)", background);

        trace.MarkPassed();
    }

    [Fact]
    public async Task MobileMenu_Expands_AndShowsItsCardPanels()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(MobileMenu_Expands_AndShowsItsCardPanels));
        await Login.LoginAsAsync(page, _treasurerId);
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync(_baseUrl + "Index");

        await page.Locator(".site-nav > summary").ClickAsync();
        await page.Locator(".nav-group > summary", new PageLocatorOptions { HasText = "Tesorería" }).First.ClickAsync();

        var reconcile = page.Locator(".nav-panel")
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Revisar ingresos" });
        await Assertions.Expect(reconcile).ToBeVisibleAsync();

        var panelBackground = await page.Locator(".nav-panel").First
            .EvaluateAsync<string>("el => getComputedStyle(el).backgroundColor");
        Assert.Equal("rgb(255, 255, 255)", panelBackground);

        var overflow = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"El menu movil provoca {overflow}px de scroll horizontal.");

        trace.MarkPassed();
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
}
