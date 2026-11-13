using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Members;

public sealed class MemberRegistrationTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _secretaryId;
    private int _treasurerId;
    private int _plainId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        var now = DateTime.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            _secretaryId = AddMember(db, 1, "Secretaria", "Junta", "secretaria@example.org", now);
            _treasurerId = AddMember(db, 2, "Tresorer", "Junta", "tesorero@example.org", now);
            _plainId = AddMember(db, 3, "Socio", "Raso", "socio@example.org", now);
            db.MemberRoles.Add(new MemberRole { MemberId = _secretaryId, Role = AppRole.Secretary });
            db.MemberRoles.Add(new MemberRole { MemberId = _treasurerId, Role = AppRole.Treasurer });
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
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    private static int AddMember(AsociaDbContext db, int number, string firstName, string lastName, string email, DateTime now)
    {
        var member = new Member
        {
            MemberNumber = number,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            JoinedOn = DateOnly.FromDateTime(now),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(member);
        db.SaveChanges();
        return member.Id;
    }

    [Fact]
    public async Task Secretary_CreatesMember_AppearsInList_WithJoinedHistory()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _secretaryId);
        await page.GotoAsync($"{_baseUrl}Members/Create");

        // El numero se propone automaticamente.
        var proposed = await page.GetByLabel("Número de socio").InputValueAsync();
        Assert.False(string.IsNullOrWhiteSpace(proposed));

        await page.GetByLabel("Nombre").FillAsync("Jordi");
        await page.GetByLabel("Apellidos").FillAsync("Vila Roca");
        await page.GetByLabel("Correo electrónico").FillAsync("jordi@example.org");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }).WaitForAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Jordi Vila Roca" })).ToBeVisibleAsync();
        await Expect(page.GetByText("Alta").First).ToBeVisibleAsync();

        await page.GotoAsync($"{_baseUrl}Members");
        await Expect(page.GetByText("Jordi Vila Roca")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Treasurer_CanView_ButCannotCreate_PlainMember_Forbidden()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _treasurerId);

        var listResponse = await page.GotoAsync($"{_baseUrl}Members");
        Assert.Equal(200, listResponse?.Status);
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Socios" })).ToBeVisibleAsync();
        Assert.Equal(0, await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Nueva alta" }).CountAsync());

        var createResponse = await page.GotoAsync($"{_baseUrl}Members/Create");
        Assert.Equal(403, createResponse?.Status);

        var plainPage = await _browser.NewPageAsync();
        await Login.LoginAsAsync(plainPage, _plainId);
        var forbidden = await plainPage.GotoAsync($"{_baseUrl}Members");
        Assert.Equal(403, forbidden?.Status);
    }
}
