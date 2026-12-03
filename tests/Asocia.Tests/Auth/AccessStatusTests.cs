using System.Net;
using Asocia.Core.Auth;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Auth;

// Tarea 034: Login con ?email= (invitación) y estado de acceso.
public sealed class AccessStatusTests
{
    // El GET con ?email= redirige a una URL limpia y el formulario aparece
    // con el email ya escrito.
    [Fact]
    public async Task LoginGet_WithEmail_RedirectsWithoutParam_AndPrefillsForm()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var client = fixture.Client;

        var get = await client.GetAsync("/Auth/Login?email=nova%40example.org");

        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        var location = get.Headers.Location?.ToString() ?? "";
        Assert.DoesNotContain("email=", location, StringComparison.Ordinal);
        Assert.DoesNotContain("nova", location, StringComparison.Ordinal);

        var page = await client.GetAsync(get.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = System.Net.WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.Contains("value=\"nova@example.org\"", html, StringComparison.Ordinal);
    }

    // Sin ?email= el formulario aparece vacío.
    [Fact]
    public async Task LoginGet_WithoutEmail_ShowsEmptyForm()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());

        var page = await fixture.Client.GetAsync("/Auth/Login");

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = System.Net.WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.DoesNotContain("value=\"nova@example.org\"", html, StringComparison.Ordinal);
    }

    // Al usar un enlace mágico válido, LastLoginAtUtc toma la hora actual.
    [Fact]
    public async Task VerifyConsume_SetsLastLoginAtUtc()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "ultim@example.org");

        var expected = fixture.Time.GetUtcNow().UtcDateTime;
        var raw = await RequestLinkAsync(fixture, member.Email!);
        var login = await ConsumeAsync(fixture, raw);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(expected, (await db.Members.SingleAsync(m => m.Id == member.Id)).LastLoginAtUtc);
        }

        // Un segundo acceso actualiza la hora.
        fixture.Time.Advance(TimeSpan.FromHours(2));
        var later = fixture.Time.GetUtcNow().UtcDateTime;
        var second = await RequestLinkAsync(fixture, member.Email!);
        Assert.Equal(HttpStatusCode.Redirect, (await ConsumeAsync(fixture, second)).StatusCode);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(later, (await db.Members.SingleAsync(m => m.Id == member.Id)).LastLoginAtUtc);
        }
    }

    // Un enlace inválido no marca ningún acceso.
    [Fact]
    public async Task VerifyConsume_InvalidLink_DoesNotSetLastLogin()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "cap@example.org");

        var response = await ConsumeAsync(fixture, "enlace-que-no-existe");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Null((await db.Members.SingleAsync(m => m.Id == member.Id)).LastLoginAtUtc);
        }
    }

    private static async Task<string> RequestLinkAsync(AuthFixture fixture, string email)
    {
        var before = await CountOutboxForAsync(fixture.Services, email);
        // Recién entrado, /Auth/Login redirige a la portada. La portada (/) ya
        // es React desde la tarea 240, así que el formulario de salir de Razor
        // se saca de /Index, que sigue respondiendo.
        var probe = await fixture.Client.GetAsync("/Auth/Login");
        var tokenUrl = probe.StatusCode == HttpStatusCode.OK ? "/Auth/Login" : "/Index";
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, tokenUrl);
        var post = await AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = email },
            token);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        await AuthFixture.WaitForOutboxAsync(fixture.Services, email, before + 1);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages
            .Where(m => m.ToAddress == email)
            .OrderByDescending(m => m.Id)
            .FirstAsync();
        var html = AuthFixture.DecryptBody(fixture.Services, row.HtmlBody);
        return AuthFixture.ExtractTokenFromOutbox(html);
    }

    private static async Task<HttpResponseMessage> ConsumeAsync(AuthFixture fixture, string raw)
    {
        var url = "/Auth/Verify?token=" + Uri.EscapeDataString(raw);
        var get = await fixture.Client.GetAsync(url);
        if (get.StatusCode != HttpStatusCode.Redirect)
        {
            return get;
        }

        var location = get.Headers.Location?.ToString() ?? "";
        // El POST de consumo lo hace la pagina Razor de verify: si la vuelta
        // es la portada Razor se usa /Index (la portada / ya es React).
        var formUrl = location == "/" ? "/Index" : location;
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, formUrl);
        return await AuthFixture.PostFormAsync(fixture.Client, formUrl, new Dictionary<string, string>(), token);
    }

    private static async Task<int> CountOutboxForAsync(IServiceProvider services, string email)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.OutboxMessages.CountAsync(m => m.ToAddress == email);
    }
}
