using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Email;

public sealed class OutboxTests(ITestOutputHelper output) : IAsyncLifetime
{
    private const string SecretBody = "Cos secret del missatge que no s'ha de mostrar mai";

    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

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

    private async Task<int> SeedAsync()
    {
        using var scope = _factory!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var member = new Asocia.Core.Members.Member
        {
            MemberNumber = 1001,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "admin@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
        };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = AppRole.Admin });

        var now = DateTime.UtcNow;
        db.OutboxMessages.Add(
            new OutboxMessage
            {
                ToAddress = "pendent@example.org",
                Subject = "Avis pendent",
                HtmlBody = $"<p>{SecretBody}</p>",
                TextBody = SecretBody,
                Priority = EmailPriority.Normal,
                Status = OutboxStatus.Pending,
                NotBeforeUtc = now,
                CreatedAtUtc = now,
                Category = "notice",
            });
        db.OutboxMessages.Add(
            new OutboxMessage
            {
                ToAddress = "fallit@example.org",
                Subject = "Avis fallit",
                HtmlBody = "<p>Hola</p>",
                TextBody = "Hola",
                Priority = EmailPriority.Normal,
                Status = OutboxStatus.Failed,
                Attempts = 5,
                NotBeforeUtc = now,
                CreatedAtUtc = now,
                LastError = "InvalidOperationException: error simulat",
                Category = "notice",
            });
        await db.SaveChangesAsync();

        return member.Id;
    }

    [Fact]
    public async Task Outbox_ShowsPendingAndFailed_AndRetryWorks()
    {
        var adminId = await SeedAsync();

        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, adminId);
        await page.GotoAsync(_baseUrl + "Email/Outbox");

        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cola de emails" })
            .WaitForAsync();
        await page.GetByText("Pendientes: 1").WaitForAsync();
        await page.GetByText("Avis fallit").WaitForAsync();
        Assert.DoesNotContain(SecretBody, await page.ContentAsync(), StringComparison.Ordinal);

        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Reintentar los fallidos" })
            .ClickAsync();
        await page.GetByText("No hay mensajes fallidos.").WaitForAsync();
        await page.GetByText("Pendientes: 2").WaitForAsync();

        using var scope = _factory!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(2, await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Pending));
    }
}
