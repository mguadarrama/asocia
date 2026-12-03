using System.Text.RegularExpressions;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Members;

// Tarea 034: alta con invitación marcada, email en el buzón de pruebas,
// «Invitado el» en la ficha y «Último acceso» después de entrar.
public sealed class MemberInvitationTests(ITestOutputHelper output) : IAsyncLifetime
{
    private Auth.MagicLinkKestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";

    public async Task InitializeAsync()
    {
        _factory = new Auth.MagicLinkKestrelFactory();
        _factory.Settings["Auth:PublicBaseUrl"] = "https://associacio.example";
        _factory.Settings["Email:Smtp:Host"] = "smtp.example.org";
        _factory.Settings["Email:FromAddress"] = "no-reply@example.org";
        _factory.Settings["Email:PollSeconds"] = "1";
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);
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
            await db.SaveChangesAsync();
            db.MemberRoles.Add(new MemberRole { MemberId = secretary.Id, Role = AppRole.Secretary });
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

    [Fact]
    public async Task Create_WithInvitation_Arrives_AndDetailsShowsInvitedThenLastLogin()
    {
        var secretaryPage = await _browser!.NewPageAsync();
        await SignInAsync(secretaryPage, "secretaria@example.org", "Secretaria Junta");
        await secretaryPage.GotoAsync($"{_baseUrl}Members/Create");

        // La casilla de invitación viene marcada por defecto.
        await Expect(secretaryPage.GetByLabel("Enviar invitación por email")).ToBeCheckedAsync();

        await secretaryPage.GetByLabel("Nombre").FillAsync("Nova");
        await secretaryPage.GetByLabel("Apellidos").FillAsync("Socia Alta");
        await secretaryPage.GetByLabel("Correo electrónico").FillAsync("nova@example.org");
        await secretaryPage.GetByLabel("Cotitular").FillAsync("Parella Nova");
        await secretaryPage.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await secretaryPage.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }).WaitForAsync();
        await Expect(secretaryPage.GetByText("Nova Socia Alta")).ToBeVisibleAsync();
        await Expect(secretaryPage.GetByText("Parella Nova")).ToBeVisibleAsync();
        await Expect(secretaryPage.GetByText("Invitado el").First).ToBeVisibleAsync();
        var detailsUrl = secretaryPage.Url;
        output.WriteLine("invitación marcada y ficha con Invitado el");

        // La invitación llega al buzón de pruebas: con enlace al login, sin token.
        var invitation = await WaitForLatestEmailAsync("nova@example.org", TimeSpan.FromSeconds(60), alreadyReceived: 0);
        Assert.Contains("/Auth/Login?email=nova%40example.org", invitation.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", invitation.TextBody, StringComparison.Ordinal);
        output.WriteLine("invitación recibida");

        // La socia entra con un enlace mágico en otro contexto (ya tenía la
        // invitación, así que su segundo email es el enlace).
        var memberContext = await _browser.NewContextAsync();
        var memberPage = await memberContext.NewPageAsync();
        await SignInAsync(memberPage, "nova@example.org", "Nova Socia Alta", alreadyReceived: 1);
        await memberContext.DisposeAsync();

        // La ficha muestra ahora el último acceso.
        await secretaryPage.GotoAsync(detailsUrl);
        await Expect(secretaryPage.GetByText("Último acceso").First).ToBeVisibleAsync();
        output.WriteLine("Último acceso visible");
    }

    private async Task SignInAsync(IPage page, string email, string fullName, int alreadyReceived = 0)
    {
        await page.GotoAsync($"{_baseUrl}Auth/Login");
        await page.GetByLabel("Email").FillAsync(email);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Enviar el enlace" }).ClickAsync();
        await page.GetByText("Si este email está en el registro").WaitForAsync();

        var magic = await WaitForLatestEmailAsync(email, TimeSpan.FromSeconds(60), alreadyReceived);
        var token = ExtractToken(magic.TextBody);

        await page.GotoAsync($"{_baseUrl}Auth/Verify?token={Uri.EscapeDataString(token)}");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Entrar" }).ClickAsync();
        // La portada / ya es React; la de Razor sigue en /Index.
        await page.GotoAsync($"{_baseUrl}Index");
        await page.GetByText(fullName).WaitForAsync();
    }

    // Espera hasta que el transporte en memoria tenga más emails que los ya
    // recibidos y devuelve el último (la invitación llega primero y el
    // enlace mágico después).
    private async Task<EmailMessage> WaitForLatestEmailAsync(string to, TimeSpan timeout, int alreadyReceived)
    {
        var factory = _factory ?? throw new InvalidOperationException("Sin fabrica.");
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = factory.Emails.Sent.Where(m => m.ToAddress == to).ToList();
            if (found.Count > alreadyReceived)
            {
                return found.Last();
            }

            await Task.Delay(500);
        }

        throw new TimeoutException($"Sin email para {to} a tiempo.");
    }

    private static string ExtractToken(string body)
    {
        var match = Regex.Match(body, @"token=([A-Za-z0-9\-_]+)");
        Assert.True(match.Success, "El email no trae enlace con token.");
        return match.Groups[1].Value;
    }
}
