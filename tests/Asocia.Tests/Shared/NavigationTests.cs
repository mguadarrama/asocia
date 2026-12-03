using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Shared;

// Tipo de recurso inventado para la entrada de menu de prueba.
public sealed class TestNavText;

public sealed class NavigationTests : IDisposable
{
    private const string TextKey = "TestNav_Admin_Menu";

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private WebApplicationFactory<Program> CreateFactory() =>
        new AsociaWebFactory(_data.Path).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton(new NavigationItem(
                    "/__test/admin",
                    typeof(TestNavText),
                    TextKey,
                    Policies.Admin,
                    10,
                    NavigationGroup.Main))));

    private static async Task<int> AddMemberAsync(IServiceProvider services, params AppRole[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();

        foreach (var role in roles)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    private static async Task<string> GetHtmlAsync(
        WebApplicationFactory<Program> factory,
        int memberId,
        string url = "/Index")
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    // Dos ingresos pendientes y un gasto pendiente de clasificar, con su
    // cuenta y su importación (los movimientos necesitan las dos claves).
    private static async Task SeedPendingAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        for (var i = 0; i < 2; i++)
        {
            db.BankTransactions.Add(new BankTransaction
            {
                BankAccountId = account.Id,
                ImportId = import.Id,
                BookingDate = new DateOnly(2027, 3, 10 + i),
                ValueDate = new DateOnly(2027, 3, 10 + i),
                Movement = "REBUT",
                Details = "QUOTA EXEMPLE",
                Amount = 30m,
                Fingerprint = Guid.NewGuid().ToString("N"),
                Status = BankTransactionStatus.Unreviewed,
            });
        }

        db.BankTransactions.Add(new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = new DateOnly(2027, 3, 12),
            ValueDate = new DateOnly(2027, 3, 12),
            Movement = "REBUT",
            Details = "DESPESA EXEMPLE",
            Amount = -12m,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        });

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task AdminMenuItem_Hidden_FromMemberWithoutRoles()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.DoesNotContain(TextKey, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminMenuItem_Visible_ToAdmin()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Admin);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.Contains(TextKey, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Member_SeesOnlyHome()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.Contains(">Inicio</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Socios</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Tesorería</summary>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Ajustes</summary>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoardMember_SeesMembersAndStatementOnly()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Secretary);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.Contains(">Socios</a>", html, StringComparison.Ordinal);
        Assert.Contains(">Tesorería</summary>", html, StringComparison.Ordinal);
        Assert.Contains("Estado de cuentas", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Importar extracto</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Revisar ingresos", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Ajustes</summary>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Treasurer_SeesFullTreasuryAndTreasurySettings()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.Contains("Revisar ingresos", html, StringComparison.Ordinal);
        Assert.Contains("Clasificar movimientos", html, StringComparison.Ordinal);
        Assert.Contains("Caja", html, StringComparison.Ordinal);
        Assert.Contains("Movimientos del banco", html, StringComparison.Ordinal);
        Assert.Contains("Quién debe qué", html, StringComparison.Ordinal);
        Assert.Contains("Estado de cuentas", html, StringComparison.Ordinal);
        Assert.Contains(">Ajustes</summary>", html, StringComparison.Ordinal);
        Assert.Contains("Tipos de cuota", html, StringComparison.Ordinal);
        Assert.Contains("Cuentas bancarias", html, StringComparison.Ordinal);
        Assert.Contains("Cajas", html, StringComparison.Ordinal);
        Assert.Contains("Historial de importaciones", html, StringComparison.Ordinal);
        Assert.Contains(">Tesorería</li>", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Asociación</li>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Configuración", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Roles", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Emails", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_SeesEverything()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Admin);

        var html = await GetHtmlAsync(factory, memberId);

        Assert.Contains(">Socios</a>", html, StringComparison.Ordinal);
        Assert.Contains("Revisar ingresos", html, StringComparison.Ordinal);
        Assert.Contains(">Ajustes</summary>", html, StringComparison.Ordinal);
        Assert.Contains(">Tesorería</li>", html, StringComparison.Ordinal);
        Assert.Contains(">Asociación</li>", html, StringComparison.Ordinal);
        Assert.Contains("Configuración", html, StringComparison.Ordinal);
        Assert.Contains("Roles", html, StringComparison.Ordinal);
        Assert.Contains("Emails", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_ShowsBadgeWithPendingIncomes()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await SeedPendingAsync(factory.Services);

        var html = await GetHtmlAsync(factory, memberId);

        var link = html.IndexOf("Revisar ingresos", StringComparison.Ordinal);
        Assert.True(link >= 0, "No aparece Revisar ingresos en el menú.");
        var fragment = html[link..Math.Min(html.Length, link + 250)];
        Assert.Contains("class=\"badge", fragment, StringComparison.Ordinal);
        Assert.Contains(">2</span>", fragment, StringComparison.Ordinal);

        var classify = html.IndexOf("Clasificar movimientos", StringComparison.Ordinal);
        Assert.True(classify >= 0, "No aparece Clasificar movimientos en el menú.");
        var classifyFragment = html[classify..Math.Min(html.Length, classify + 250)];
        Assert.Contains(">1</span>", classifyFragment, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_ShowsNoBadgeWhenNothingPending()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var html = await GetHtmlAsync(factory, memberId);

        var link = html.IndexOf("Revisar ingresos", StringComparison.Ordinal);
        Assert.True(link >= 0, "No aparece Revisar ingresos en el menú.");
        var fragment = html[link..Math.Min(html.Length, link + 250)];
        Assert.DoesNotContain("nav-link__badge", fragment, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CurrentPage_IsMarkedWithAriaCurrent()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var members = await GetHtmlAsync(factory, memberId, "/Members");

        Assert.Matches(
            new Regex("href=\"/Members\"\\s+aria-current=\"page\""),
            members);

        var import = await GetHtmlAsync(factory, memberId, "/Banking/Import");

        Assert.Matches(
            new Regex("class=\"nav-group nav-group--current\"[^>]*data-nav-group"),
            import);
        Assert.Matches(
            new Regex("aria-current=\"true\">\\s*Tesorería"),
            import);
        Assert.Matches(
            new Regex("href=\"/Banking/Import\"\\s+aria-current=\"page\""),
            import);
    }
}
