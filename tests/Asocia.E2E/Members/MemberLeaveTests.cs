using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Members;

// Cambiar la fecha y el motivo de una baja desde la ficha del socio.
public sealed class MemberLeaveTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _secretaryId;
    private int _memberId;
    private int _activeMemberId;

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
            var member = new Member
            {
                MemberNumber = 2,
                FirstName = "Joan",
                LastName = "Baixa Cas",
                Email = "joan@example.org",
                JoinedOn = new DateOnly(2026, 1, 10),
                LeftOn = new DateOnly(2026, 2, 10),
                LeaveReason = LeaveReason.Voluntary,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            var active = new Member
            {
                MemberNumber = 3,
                FirstName = "Anna",
                LastName = "Activa Cas",
                Email = "anna@example.org",
                JoinedOn = new DateOnly(2026, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.AddRange(secretary, member, active);
            await db.SaveChangesAsync();
            db.MemberRoles.Add(new MemberRole { MemberId = secretary.Id, Role = AppRole.Secretary });
            await db.SaveChangesAsync();

            _secretaryId = secretary.Id;
            _memberId = member.Id;
            _activeMemberId = active.Id;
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

    [Fact]
    public async Task Secretary_ChangesLeaveDateAndReason_FromDetails()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _secretaryId);
        await page.GotoAsync($"{_baseUrl}Members/Details/{_memberId}");

        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Cambiar baja" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cambiar la baja — Joan Baixa Cas" }))
            .ToBeVisibleAsync();

        await page.GetByLabel("Fecha de baja").FillAsync("15/03/2026");
        await page.GetByLabel("Motivo de la baja")
            .SelectOptionAsync(new SelectOptionValue { Label = "Impago de cuotas" });
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("De baja desde el 15/03/2026")).ToBeVisibleAsync();
        await Expect(page.GetByText("Impago de cuotas").First).ToBeVisibleAsync();
        await Expect(page.GetByText("Baja modificada")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Secretary_LeavesMember_WritingTheDateAsDayMonthYear()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context, nameof(Secretary_LeavesMember_WritingTheDateAsDayMonthYear));
        await Login.LoginAsAsync(page, _secretaryId);
        await page.GotoAsync($"{_baseUrl}Members/Details/{_activeMemberId}");

        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Dar de baja" }).ClickAsync();
        await page.GetByLabel("Fecha de baja").FillAsync("15/03/2026");
        await page.GetByLabel("Motivo de la baja")
            .SelectOptionAsync(new SelectOptionValue { Label = "Voluntaria" });
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Confirmar baja" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("De baja desde el 15/03/2026")).ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
