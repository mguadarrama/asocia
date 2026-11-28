using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Members;

// Dar de baja a un socio y anonimizar sus datos personales escribiendo su
// número de socio. La ficha queda como «Exsocio nº X» con la etiqueta
// «Anonimizado».
public sealed class MemberAnonymizeTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _adminId;
    private int _memberId;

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

            var admin = new Member
            {
                MemberNumber = 1,
                FirstName = "Ada",
                LastName = "Ministra",
                Email = "admin@example.org",
                JoinedOn = new DateOnly(2026, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            var member = new Member
            {
                MemberNumber = 2,
                FirstName = "Joan",
                LastName = "Vila Roca",
                Email = "joan@example.org",
                JoinedOn = new DateOnly(2026, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.AddRange(admin, member);
            await db.SaveChangesAsync();
            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = AppRole.Admin });
            await db.SaveChangesAsync();

            _adminId = admin.Id;
            _memberId = member.Id;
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
    public async Task Admin_LeavesAndAnonymizesMember_WritingTheNumber()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(Admin_LeavesAndAnonymizesMember_WritingTheNumber));
        await Login.LoginAsAsync(page, _adminId);

        await page.GotoAsync($"{_baseUrl}Members/Details/{_memberId}");
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Dar de baja" }).ClickAsync();
        await page.GetByLabel("Fecha de baja").FillAsync("01/04/2027");
        await page.GetByLabel("Motivo de la baja")
            .SelectOptionAsync(new SelectOptionValue { Label = "Voluntaria" });
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Confirmar baja" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("De baja desde el 01/04/2027")).ToBeVisibleAsync();

        // Sin plazo de conservación configurado, la ficha avisa y exige la
        // marca del derecho de supresión del exsocio.
        await Expect(page.GetByText("Todavía no ha pasado el plazo de conservación")).ToBeVisibleAsync();
        await page.GetByLabel("El exsocio ha pedido que se borren sus datos (derecho de supresión)")
            .CheckAsync();
        await page.GetByLabel("Escribe el número de socio (2) para confirmar").FillAsync("2");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Anonimizar datos personales" }).ClickAsync();

        await Expect(page.GetByText("Exsocio nº 2")).ToBeVisibleAsync();
        await Expect(page.GetByText("Anonimizado").First).ToBeVisibleAsync();
        await Expect(page.GetByText("Los datos personales de este socio se han borrado")).ToBeVisibleAsync();
        // El historial saca el nombre del administrador de su ficha.
        await Expect(page.GetByText("Anonimizado a petición del exsocio por Ada Ministra")).ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
