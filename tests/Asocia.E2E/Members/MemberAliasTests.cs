using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Members;

public sealed class MemberAliasTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _secretaryId;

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
            var secretary = new Member
            {
                MemberNumber = 1,
                FirstName = "Secretaria",
                LastName = "Junta",
                Email = "secretaria@example.org",
                JoinedOn = DateOnly.FromDateTime(now),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.Add(secretary);
            db.SaveChanges();
            _secretaryId = secretary.Id;
            db.MemberRoles.Add(new MemberRole { MemberId = _secretaryId, Role = AppRole.Secretary });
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
    public async Task Secretary_CreatesMemberWithAlias_SeesItInDetails()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Secretary_CreatesMemberWithAlias_SeesItInDetails));
        await Login.LoginAsAsync(page, _secretaryId);
        await page.GotoAsync($"{_baseUrl}Members/Create");

        await page.GetByLabel("Nombre").FillAsync("Jordi");
        await page.GetByLabel("Apellidos").FillAsync("Vila Roca");
        await page.GetByLabel("Correo electrónico").FillAsync("jordi-alias@example.org");
        await page.GetByLabel("Alias").FillAsync("Parella Pere");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }).WaitForAsync();
        await Expect(page.GetByText("Parella Pere")).ToBeVisibleAsync();

        trace.MarkPassed();
    }

    [Fact]
    public async Task LeavePage_ShowsImmediateEffectNotice()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(LeavePage_ShowsImmediateEffectNotice));
        await Login.LoginAsAsync(page, _secretaryId);

        int memberId;
        using (var scope = _factory!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = DateTime.UtcNow;
            var member = new Member
            {
                MemberNumber = 7,
                FirstName = "Jordi",
                LastName = "Vila Roca",
                Email = "jordi-baja@example.org",
                JoinedOn = DateOnly.FromDateTime(now),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            memberId = member.Id;
        }

        await page.GotoAsync($"{_baseUrl}Members/Leave/{memberId}");
        await Expect(page.GetByText("efecto inmediato")).ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
