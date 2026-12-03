using System.Net;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Asocia.E2E.Settings;

// Tipo de recurso inventado para la entrada de menú de prueba con
// política Treasury (sin resx: el layout muestra la propia clave).
public sealed class TreasuryNavText;

public sealed class SettingsTests : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;
    private string _dataPath = "";
    private string _baseUrl = "";
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async Task InitializeAsync()
    {
        var factory = new TreasuryMenuFactory();
        _factory = factory;
        _dataPath = factory.DataPath;

        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");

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

    private async Task<int> AddMemberAsync(AppRole[]? roles = null, string firstName = "Jordi", string lastName = "Vidal Rius")
    {
        using var scope = _factory!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = DateTime.UtcNow;
        var member = new Member
        {
            MemberNumber = Random.Shared.Next(10000, 99999),
            FirstName = firstName,
            LastName = lastName,
            Email = $"soci-{Guid.NewGuid():N}@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        foreach (var role in roles ?? [])
        {
            db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = role });
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    [Fact]
    public async Task ChangeName_HeaderShowsNewName()
    {
        var adminId = await AddMemberAsync([AppRole.Admin]);
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, adminId);
        await page.GotoAsync(_baseUrl + "Settings/Association");

        await page.GetByLabel("Nombre", new PageGetByLabelOptions { Exact = true }).FillAsync("Colla Inventada de Proves");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();
        await page.GetByText("Configuración guardada.").WaitForAsync();

        await page.GotoAsync(_baseUrl + "Index");
        await Assertions.Expect(page.Locator("header .association-brand")).ToContainTextAsync("Colla Inventada de Proves");
    }

    [Fact]
    public async Task NonAdmin_GetsForbidden_AndSeesNoSettingsMenu()
    {
        var plainId = await AddMemberAsync();
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, plainId);

        var association = await page.GotoAsync(_baseUrl + "Settings/Association");
        Assert.Equal((int)HttpStatusCode.Forbidden, association?.Status);
        var roles = await page.GotoAsync(_baseUrl + "Settings/Roles");
        Assert.Equal((int)HttpStatusCode.Forbidden, roles?.Status);

        await page.GotoAsync(_baseUrl + "Index");
        Assert.Equal(0, await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Configuración" }).CountAsync());
        Assert.Equal(0, await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Roles" }).CountAsync());
        Assert.Equal(1, await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Inicio" }).CountAsync());
    }

    [Fact]
    public async Task MakeTreasurer_SeesTreasuryMenuEntry()
    {
        var adminId = await AddMemberAsync([AppRole.Admin]);
        var martaId = await AddMemberAsync([], "Marta", "Puig Soler");

        var adminPage = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(adminPage, adminId);
        await adminPage.GotoAsync(_baseUrl + "Settings/Roles");

        var search = adminPage.GetByLabel("Buscar socio");
        await search.FillAsync("marta");
        await adminPage.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Buscar" }).ClickAsync();
        var row = adminPage.Locator("form.member-roles", new PageLocatorOptions { HasText = "Marta Puig Soler" });
        await row.GetByLabel("Tesorero", new LocatorGetByLabelOptions { Exact = true }).CheckAsync();
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Guardar" }).ClickAsync();
        await adminPage.GetByText("Roles actualizados.").WaitForAsync();

        var martaPage = await _browser.NewPageAsync();
        await Login.LoginAsAsync(martaPage, martaId);
        await martaPage.GotoAsync(_baseUrl + "Index");
        await Assertions.Expect(martaPage.GetByText("TestNav_Treasury_Entry")).ToBeVisibleAsync();
    }
}
