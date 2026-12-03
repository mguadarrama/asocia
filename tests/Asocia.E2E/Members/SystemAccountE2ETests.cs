using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Asocia.E2E.Members;

// Ajustes → Roles: el administrador crea una cuenta técnica, que entra con
// el enlace mágico pero no aparece en el registro de socios.
public sealed class SystemAccountE2ETests : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _adminId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString()
            ?? throw new InvalidOperationException("Kestrel no publico su direccion.");

        var now = DateTime.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var admin = new Member
            {
                MemberNumber = 1,
                FirstName = "Admin",
                LastName = "Inventat",
                Email = "admin@example.org",
                JoinedOn = DateOnly.FromDateTime(now),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.Add(admin);
            await db.SaveChangesAsync();
            _adminId = admin.Id;
            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = AppRole.Admin });
            await db.SaveChangesAsync();
        }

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
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    [Fact]
    public async Task Admin_CreatesSystemAccount_ThatSignsInAndIsNotInMemberList()
    {
        const string email = "voluntari@example.org";
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _adminId);
        await page.GotoAsync(_baseUrl + "Settings/Roles");

        await page.GetByLabel("Nombre", new PageGetByLabelOptions { Exact = true })
            .FillAsync("Tècnic E2E");
        await page.GetByLabel("Email", new PageGetByLabelOptions { Exact = true })
            .FillAsync(email);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Crear cuenta" })
            .ClickAsync();
        await page.GetByText("Cuenta técnica creada.").WaitForAsync();
        await Assertions.Expect(page.GetByText(email)).ToBeVisibleAsync();

        int accountId;
        using (var scope = _factory!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var account = db.Members.Single(m => m.Email == email);
            Assert.True(account.IsSystemAccount);
            Assert.Null(account.MemberNumber);
            accountId = account.Id;
        }

        // La cuenta técnica entra y ve Inicio con su nombre.
        var techPage = await _browser.NewPageAsync();
        await Login.LoginAsAsync(techPage, accountId);
        await techPage.GotoAsync(_baseUrl + "Index");
        await Assertions.Expect(techPage.GetByText("Hola, Tècnic E2E")).ToBeVisibleAsync();

        // Y no aparece en la lista de socios.
        await page.GotoAsync(_baseUrl + "Members?Status=all");
        Assert.Equal(0, await page.GetByText(email).CountAsync());
    }
}
