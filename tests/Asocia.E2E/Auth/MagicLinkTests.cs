using System.Text.RegularExpressions;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Auth;

// Criterio 1: flujo completo con un navegador real. La socia escribe su
// email, el test lee el enlace del FakeEmailTransport, lo abre, pulsa
// «Entrar» y queda dentro con su nombre en la cabecera.
public sealed class MagicLinkTests(ITestOutputHelper output) : IAsyncLifetime
{
    private MagicLinkKestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";

    public async Task InitializeAsync()
    {
        _factory = new MagicLinkKestrelFactory();
        _factory.Settings["Auth:PublicBaseUrl"] = "https://associacio.example";
        _factory.Settings["Email:Smtp:Host"] = "smtp.example.org";
        _factory.Settings["Email:FromAddress"] = "no-reply@example.org";
        _factory.Settings["Email:PollSeconds"] = "1";
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

        await SeedMemberAsync(_factory.Services);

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
    public async Task Member_RequestsLink_AndSignsIn_WithNameInHeader()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Member_RequestsLink_AndSignsIn_WithNameInHeader));
        await page.GotoAsync($"{_baseUrl}Auth/Login");

        await page.GetByLabel("Email").FillAsync("laia@example.org");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Enviar el enlace" }).ClickAsync();

        await page
            .GetByText("Si este email está en el registro")
            .WaitForAsync();

        var email = await WaitForEmailAsync("laia@example.org", TimeSpan.FromSeconds(60));
        var token = ExtractToken(email.TextBody);
        output.WriteLine("enlace recibido");

        await page.GotoAsync($"{_baseUrl}Auth/Verify?token={Uri.EscapeDataString(token)}");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Entrar" }).ClickAsync();

        // La portada / ya es React; la pagina Razor de Inicio sigue en /Index
        // hasta su retirada y es la que comprueba esta cabecera.
        await page.GotoAsync($"{_baseUrl}Index");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Hola, Laia" })
            .WaitForAsync();
        await page.GetByText("Laia Ferrer Clos").WaitForAsync();
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Salir" }).WaitForAsync();

        trace.MarkPassed();
    }

    private static async Task SeedMemberAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);
        db.Members.Add(
            new Member
            {
                MemberNumber = 1001,
                FirstName = "Laia",
                LastName = "Ferrer Clos",
                Email = "laia@example.org",
                JoinedOn = new DateOnly(2027, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
        await db.SaveChangesAsync();
    }

    private async Task<EmailMessage> WaitForEmailAsync(string to, TimeSpan timeout)
    {
        var factory = _factory ?? throw new InvalidOperationException("Sin fabrica.");
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = factory.Emails.Sent.FirstOrDefault(m => m.ToAddress == to);
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(500);
        }

        throw new TimeoutException($"El email para {to} no ha llegado en {timeout.TotalSeconds} s.");
    }

    private static string ExtractToken(string body)
    {
        var match = Regex.Match(body, @"token=([A-Za-z0-9\-_]+)");
        Assert.True(match.Success, "El email no trae enlace con token.");
        return match.Groups[1].Value;
    }
}
