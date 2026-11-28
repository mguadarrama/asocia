using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Fees.Charges;

// Criterio 6: el tesorero genera la cuota anual, ve las 3 cuotas
// pendientes, registra un pago en efectivo y el total pendiente baja.
public sealed class ChargeFlowTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _treasurerId;
    private int _feeTypeId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

        _treasurerId = await SeedAsync(_factory.Services);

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
    public async Task Treasurer_GeneratesAnnualFee_RecordsCashPayment_PendingTotalDrops()
    {
        var page = await _browser!.NewPageAsync();
        await Login.LoginAsAsync(page, _treasurerId);

        // 1. El tesorero genera la cuota anual.
        await page.GotoAsync($"{_baseUrl}Fees/Charges/Generate");
        await page.GetByLabel("Tipo de cuota").SelectOptionAsync(_feeTypeId.ToString());
        await page.GetByLabel("Año").FillAsync("2027");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Ver periodos" }).ClickAsync();
        await page.Locator("main ul li a").First.ClickAsync();
        await page.GetByLabel("Importe").FillAsync("60,00");
        await page.GetByLabel("Concepto").FillAsync("Cuota anual 2027");
        await page.GetByLabel("Vencimiento").FillAsync("31/03/2027");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Generar cuotas" }).ClickAsync();

        // 2. Ve las 3 cuotas pendientes.
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Quién debe qué", Exact = true }).WaitForAsync();
        var index = await page.ContentAsync();
        Assert.Contains("Pagadora Exemple 1", index, StringComparison.Ordinal);
        Assert.Contains("Pagadora Exemple 2", index, StringComparison.Ordinal);
        Assert.Contains("3 cuotas", index, StringComparison.Ordinal);
        Assert.Contains("180,00", index, StringComparison.Ordinal);

        // 3. Registra un pago en efectivo en la primera deuda.
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Ver" }).First.ClickAsync();
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cuota", Exact = true }).WaitForAsync();
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Registrar pago" }).ClickAsync();
        await page.GetByLabel("Importe").FillAsync("60,00");
        await page.GetByLabel("Fecha de pago").FillAsync("15/02/2027");
        await page.GetByLabel("Método").SelectOptionAsync(PaymentMethod.Cash.ToString());
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cuota", Exact = true }).WaitForAsync();
        Assert.Contains("Pagada", await page.ContentAsync(), StringComparison.Ordinal);

        // 4. El total pendiente baja.
        await page.GotoAsync($"{_baseUrl}Fees/Charges/Index");
        var after = await page.ContentAsync();
        Assert.Contains("120,00 € pendientes", after, StringComparison.Ordinal);
        Assert.DoesNotContain("180,00 € pendientes", after, StringComparison.Ordinal);
    }

    private async Task<int> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

        var treasurer = new Member
        {
            MemberNumber = 99,
            FirstName = "Joana",
            LastName = "Tresorera Exemple",
            Email = "tresorera@example.org",
            JoinedOn = new DateOnly(2026, 12, 1),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(treasurer);
        for (var i = 1; i <= 2; i++)
        {
            db.Members.Add(new Member
            {
                MemberNumber = i,
                FirstName = "Pagadora",
                LastName = $"Exemple {i}",
                Email = $"pagadora{i}@example.org",
                JoinedOn = new DateOnly(2026, 12, 1),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
        }

        var feeType = new FeeType
        {
            Name = "Cuota anual",
            Kind = FeeKind.Periodic,
            Period = FeePeriod.Annual,
            DefaultAmount = 60,
            IsActive = true,
        };
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        db.MemberRoles.Add(new MemberRole { MemberId = treasurer.Id, Role = AppRole.Treasurer });
        await db.SaveChangesAsync();

        _feeTypeId = feeType.Id;
        return treasurer.Id;
    }
}
