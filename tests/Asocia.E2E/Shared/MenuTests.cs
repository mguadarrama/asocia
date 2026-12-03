using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Asocia.E2E.Shared;

public sealed class MenuTests : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;
    private string _dataPath = "";
    private string _baseUrl = "";
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async Task InitializeAsync()
    {
        var factory = new KestrelFactory();
        _factory = factory;
        _dataPath = factory.DataPath;

        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString()
            ?? throw new InvalidOperationException("Kestrel no publicó su dirección.");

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
        _factory?.Dispose();

        if (!string.IsNullOrEmpty(_dataPath))
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(_dataPath, recursive: true);
        }
    }

    private async Task<int> AddTreasurerAsync()
    {
        using var scope = _factory!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = DateTime.UtcNow;
        var member = new Member
        {
            MemberNumber = Random.Shared.Next(10000, 99999),
            FirstName = "Jordi",
            LastName = "Vidal Rius",
            Email = $"soci-{Guid.NewGuid():N}@example.org",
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

    [Fact]
    public async Task Treasurer_OpensTreasury_AndReachesReconcile()
    {
        var memberId = await AddTreasurerAsync();
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, memberId);
        await page.GotoAsync(_baseUrl + "Index");

        var treasury = page.Locator(".nav-group > summary", new() { HasText = "Tesorería" }).First;
        await treasury.ClickAsync();
        var reconcile = page.Locator(".nav-panel")
            .GetByRole(AriaRole.Link, new() { Name = "Revisar ingresos" });
        await Assertions.Expect(reconcile).ToBeVisibleAsync();
        await reconcile.ClickAsync();

        Assert.Contains("/Banking/Reconcile", page.Url, StringComparison.Ordinal);
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Revisar ingresos" }))
            .ToBeVisibleAsync();
    }

    [Fact]
    public async Task MobileMenu_ExpandsTreasury_WithoutHorizontalScroll()
    {
        var memberId = await AddTreasurerAsync();
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, memberId);
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync(_baseUrl + "Index");

        await page.Locator(".site-nav > summary").ClickAsync();
        var treasury = page.Locator(".nav-group > summary", new() { HasText = "Tesorería" }).First;
        await treasury.ClickAsync();

        await Assertions.Expect(page.Locator(".nav-panel")
            .GetByRole(AriaRole.Link, new() { Name = "Revisar ingresos" }))
            .ToBeVisibleAsync();

        var overflow = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"El menú móvil provoca {overflow}px de scroll horizontal.");
    }

    [Fact]
    public async Task Keyboard_TabAndEnter_OpensGroup()
    {
        var memberId = await AddTreasurerAsync();
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, memberId);
        await page.GotoAsync(_baseUrl + "Index");

        var treasury = page.Locator(".nav-group > summary", new() { HasText = "Tesorería" }).First;
        var focused = false;
        for (var i = 0; i < 20 && !focused; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            focused = await treasury.EvaluateAsync<bool>("el => el === document.activeElement");
        }

        Assert.True(focused, "El resumen de Tesorería no recibe el foco con Tab.");
        await page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(page.Locator(".nav-panel")
            .GetByRole(AriaRole.Link, new() { Name = "Revisar ingresos" }))
            .ToBeVisibleAsync();
    }
}
