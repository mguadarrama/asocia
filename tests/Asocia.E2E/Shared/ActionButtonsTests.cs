using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Shared;

// Tarea 053: un <a class="button"> y un <button> contiguos miden lo mismo
// (altura y radio) y comparten linea base, también cuando uno navega y el
// otro envía un formulario. En 390 px ninguna de las dos pantallas desborda.
public sealed class ActionButtonsTests(ITestOutputHelper output) : IAsyncLifetime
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

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

            var admin = new Member
            {
                MemberNumber = 1,
                FirstName = "Ada",
                LastName = "Ministra Prova",
                Email = "admin@example.org",
                JoinedOn = new DateOnly(2026, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            // Sin email: la ficha no enseña el formulario de invitación y
            // «Editar» y «Dar de baja» quedan contiguos.
            var member = new Member
            {
                MemberNumber = 2,
                FirstName = "Jordi",
                LastName = "Vila Prova",
                JoinedOn = new DateOnly(2026, 1, 10),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.AddRange(admin, member);
            await db.SaveChangesAsync();

            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = AppRole.Admin });
            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = AppRole.Treasurer });
            await db.SaveChangesAsync();

            var cash = new CashAccount
            {
                Name = "Caja de la sede",
                OpeningBalance = 100,
                OpeningDate = new DateOnly(2027, 1, 1),
                IsActive = true,
            };
            db.CashAccounts.Add(cash);
            await db.SaveChangesAsync();

            db.CashEntries.Add(new CashEntry
            {
                CashAccountId = cash.Id,
                Date = new DateOnly(2027, 2, 20),
                Description = "Gasolina",
                Amount = -20,
                CreatedAtUtc = now,
                CreatedByMemberId = admin.Id,
            });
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
    public async Task MemberDetails_EditLinkAndLeaveLink_ShareHeightAndRadius_AndFitAt390px()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _adminId);
        await page.GotoAsync($"{_baseUrl}Members/Details/{_memberId}");

        var edit = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Editar" });
        var leave = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Dar de baja" });
        await edit.WaitForAsync();
        await leave.WaitForAsync();

        await AssertSameBoxAsync(edit, leave, "Editar", "Dar de baja");
        await AssertNoHorizontalScrollAsync(page, 390, 844);

        // El enlace sigue siendo un enlace aunque se vea como botón.
        Assert.Equal("A", await edit.EvaluateAsync<string>("el => el.tagName"));
    }

    [Fact]
    public async Task Cash_EditLinkAndDeleteButton_ShareHeightAndRadius_AndFitAt390px()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _adminId);
        await page.GotoAsync($"{_baseUrl}Ledger/Cash");
        await page.GetByText("Gasolina").First.WaitForAsync();

        var edit = page.Locator("td.row-actions a", new PageLocatorOptions { HasText = "Editar" }).First;
        var delete = page.Locator("td.row-actions button", new PageLocatorOptions { HasText = "Borrar" }).First;
        await edit.WaitForAsync();
        await delete.WaitForAsync();

        await AssertSameBoxAsync(edit, delete, "Editar", "Borrar");
        await AssertNoHorizontalScrollAsync(page, 390, 844);

        // Ninguno se ha convertido en lo contrario: enlace y botón siguen siéndolo.
        Assert.Equal("A", await edit.EvaluateAsync<string>("el => el.tagName"));
        Assert.Equal("BUTTON", await delete.EvaluateAsync<string>("el => el.tagName"));
    }

    private static async Task AssertSameBoxAsync(ILocator first, ILocator second, string firstName, string secondName)
    {
        var a = await first.BoundingBoxAsync();
        var b = await second.BoundingBoxAsync();
        Assert.NotNull(a);
        Assert.NotNull(b);

        Assert.True(
            Math.Abs(a!.Height - b!.Height) <= 1,
            $"«{firstName}» mide {a.Height}px y «{secondName}» {b.Height}px: la diferencia supera 1 px.");
        Assert.True(
            Math.Abs(a.Y - b.Y) <= 1,
            $"«{firstName}» empieza en y={a.Y} y «{secondName}» en y={b.Y}: no comparten línea base.");

        var firstRadius = await RadiusAsync(first);
        var secondRadius = await RadiusAsync(second);
        Assert.Equal(firstRadius, secondRadius);
    }

    private static Task<string> RadiusAsync(ILocator element) =>
        element.EvaluateAsync<string>(
            "el => { const s = getComputedStyle(el); return [s.borderTopLeftRadius, s.borderTopRightRadius, s.borderBottomRightRadius, s.borderBottomLeftRadius].join(' '); }");

    private static async Task AssertNoHorizontalScrollAsync(IPage page, int width, int height)
    {
        await page.SetViewportSizeAsync(width, height);
        var overflow = await page.EvaluateAsync<int>(
            "document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"La pagina desborda {overflow}px a {width}px de ancho.");
    }
}
