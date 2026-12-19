using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// Los seis endpoints del contrato: csrf, login-link, verify, logout, me y
// settings/public. Los que inician sesion usan autenticacion real para
// comprobar la cookie Asocia.Auth de punta a punta.
public sealed class ApiAuthEndpointsTests
{
    [Fact]
    public async Task LoginLink_RespondsTheSame_ForKnownAndUnknownEmail()
    {
        using var fixture = new ApiFixture();
        await fixture.AddMemberAsync(email: "conocida@example.org");
        var token = await fixture.GetCsrfTokenAsync();

        var known = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "conocida@example.org" }, token);
        var unknown = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "desconocida@example.org" }, token);

        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal("", await known.Content.ReadAsStringAsync());
        Assert.Equal("", await unknown.Content.ReadAsStringAsync());
        Assert.Null(known.Headers.Location);
        Assert.Null(unknown.Headers.Location);
    }

    [Fact]
    public async Task LoginLink_EmptyEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var token = await fixture.GetCsrfTokenAsync();

        var response = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "" }, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task LoginLink_InvalidEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var token = await fixture.GetCsrfTokenAsync();

        var response = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "no-es-un-email" }, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "email",
            problem.RootElement.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task LoginLink_TooManyRequests_Returns429WithCode()
    {
        using var fixture = new ApiFixture();
        var token = await fixture.GetCsrfTokenAsync();
        HttpResponseMessage? response = null;

        for (var i = 0; i < 11; i++)
        {
            response = await fixture.PostJsonAsync(
                "/api/v1/auth/login-link", new { email = "socia@example.org" }, token);
        }

        Assert.NotNull(response);
        Assert.Equal(HttpStatusCode.TooManyRequests, response!.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.rate_limited", problem.RootElement.GetProperty("code").GetString());
    }

    // Detras de un Cloudflare Tunnel la IP de conexion es la de cloudflared:
    // con Asocia:ClientIpHeader rellena, la IP del cliente sale de esa
    // cabecera y cada IP tiene su propio contador. Agotar una no bloquea a
    // otra (issue #1).
    [Fact]
    public async Task LoginLink_ClientIpHeader_DifferentIpsHaveSeparateLimits()
    {
        using var fixture = new ApiFixture(
            configureBuilder: builder =>
            {
                builder.UseSetting("Asocia:BehindProxy", "true");
                builder.UseSetting("Asocia:ClientIpHeader", "CF-Connecting-IP");
            });
        var token = await fixture.GetCsrfTokenAsync();

        for (var i = 0; i < 10; i++)
        {
            var ok = await PostLoginLinkAsync(fixture, token, "203.0.113.10");
            Assert.Equal(HttpStatusCode.Accepted, ok.StatusCode);
        }

        var exhausted = await PostLoginLinkAsync(fixture, token, "203.0.113.10");
        Assert.Equal(HttpStatusCode.TooManyRequests, exhausted.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(exhausted);
        Assert.Equal("auth.rate_limited", problem.RootElement.GetProperty("code").GetString());

        var otherIp = await PostLoginLinkAsync(fixture, token, "203.0.113.11");
        Assert.Equal(HttpStatusCode.Accepted, otherIp.StatusCode);
    }

    // Una cabecera con valor invalida no crea una particion propia: se
    // ignora y la peticion cae en el contador de siempre (la IP de conexion
    // de TestHost), asi que dos valores invalidos distintos comparten cuota
    // y una IP valida sigue teniendo la suya.
    [Fact]
    public async Task LoginLink_ClientIpHeader_InvalidValueSharesFallbackLimit()
    {
        using var fixture = new ApiFixture(
            configureBuilder: builder =>
            {
                builder.UseSetting("Asocia:BehindProxy", "true");
                builder.UseSetting("Asocia:ClientIpHeader", "CF-Connecting-IP");
            });
        var token = await fixture.GetCsrfTokenAsync();

        for (var i = 0; i < 10; i++)
        {
            var ok = await PostLoginLinkAsync(fixture, token, "no-es-una-ip");
            Assert.Equal(HttpStatusCode.Accepted, ok.StatusCode);
        }

        var exhausted = await PostLoginLinkAsync(fixture, token, "otra-cosa-invalida");
        Assert.Equal(HttpStatusCode.TooManyRequests, exhausted.StatusCode);

        var validIp = await PostLoginLinkAsync(fixture, token, "203.0.113.12");
        Assert.Equal(HttpStatusCode.Accepted, validIp.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostLoginLinkAsync(
        ApiFixture fixture, string csrfToken, string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login-link")
        {
            Content = JsonContent.Create(new { email = "socia@example.org" }),
        };
        request.Headers.Add("X-XSRF-TOKEN", csrfToken);
        request.Headers.Add("CF-Connecting-IP", clientIp);
        return await fixture.Client.SendAsync(request);
    }

    [Fact]
    public async Task Verify_SignsIn_MeReturnsMember_LogoutClosesSession()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var member = await fixture.AddMemberAsync(email: "socia@example.org", role: AppRole.Treasurer);
        var magicToken = await fixture.AddMagicLinkTokenAsync(member.Id);
        var anonymousCsrf = await fixture.GetCsrfTokenAsync();

        var verify = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = magicToken }, anonymousCsrf);

        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        using var me = JsonDocument.Parse(await verify.Content.ReadAsStringAsync());
        Assert.Equal(member.Id, me.RootElement.GetProperty("memberId").GetInt32());
        Assert.Equal("Treasurer", me.RootElement.GetProperty("roles")[0].GetString());

        var meResponse = await fixture.Client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var sessionCsrf = await fixture.GetCsrfTokenAsync();
        var logout = await fixture.PostJsonAsync("/api/v1/auth/logout", new { }, sessionCsrf);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var afterLogout = await fixture.Client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Verify_InvalidToken_ReturnsAuthLinkInvalid()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var csrf = await fixture.GetCsrfTokenAsync();

        var response = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = "token-inventado" }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.link_invalid", problem.RootElement.GetProperty("code").GetString());
    }

    // El ultimo acceso se guarda al consumir un enlace valido, con la hora
    // del TimeProvider, y no cambia con un enlace caducado, usado o falso.
    [Fact]
    public async Task Verify_ValidLink_SetsLastLoginAtUtcFromTimeProvider()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var member = await fixture.AddMemberAsync(email: "ultimo-acceso@example.org");
        var magicToken = await fixture.AddMagicLinkTokenAsync(member.Id, "token-valido");
        var csrf = await fixture.GetCsrfTokenAsync();

        var verify = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = magicToken }, csrf);

        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal(
            fixture.Time.GetUtcNow().UtcDateTime,
            await LastLoginAsync(fixture, member.Id));
    }

    [Fact]
    public async Task Verify_ExpiredLink_DoesNotSetLastLoginAtUtc()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var member = await fixture.AddMemberAsync(email: "caducado@example.org");
        var magicToken = await fixture.AddMagicLinkTokenAsync(member.Id, "token-caducado");
        var csrf = await fixture.GetCsrfTokenAsync();
        fixture.Time.Advance(TimeSpan.FromMinutes(16));

        var verify = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = magicToken }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, verify.StatusCode);
        Assert.Null(await LastLoginAsync(fixture, member.Id));
    }

    [Fact]
    public async Task Verify_UsedLink_DoesNotChangeLastLoginAtUtc()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var member = await fixture.AddMemberAsync(email: "usado@example.org");
        var magicToken = await fixture.AddMagicLinkTokenAsync(member.Id, "token-usado");
        var csrf = await fixture.GetCsrfTokenAsync();
        await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = magicToken }, csrf);
        var firstLogin = await LastLoginAsync(fixture, member.Id);
        Assert.NotNull(firstLogin);

        fixture.Time.Advance(TimeSpan.FromHours(1));
        var secondCsrf = await fixture.GetCsrfTokenAsync();

        var retry = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = magicToken }, secondCsrf);

        Assert.Equal(HttpStatusCode.BadRequest, retry.StatusCode);
        Assert.Equal(firstLogin, await LastLoginAsync(fixture, member.Id));
    }

    [Fact]
    public async Task Verify_UnknownToken_DoesNotSetLastLoginAtUtc()
    {
        using var fixture = new ApiFixture(realAuthentication: true);
        var member = await fixture.AddMemberAsync(email: "falso@example.org");
        var csrf = await fixture.GetCsrfTokenAsync();

        var verify = await fixture.PostJsonAsync(
            "/api/v1/auth/verify", new { token = "token-que-no-existe" }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, verify.StatusCode);
        Assert.Null(await LastLoginAsync(fixture, member.Id));
    }

    private static async Task<DateTime?> LastLoginAsync(ApiFixture fixture, int memberId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.Members
            .AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => m.LastLoginAtUtc)
            .SingleAsync();
    }

    [Fact]
    public async Task SettingsPublic_IsAnonymous_AndReturnsOnlyPublicData()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/settings/public");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Asocia", body.RootElement.GetProperty("associationName").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("shortName").ValueKind);
        Assert.Equal("es", body.RootElement.GetProperty("defaultCulture").GetString());
        Assert.False(body.RootElement.GetProperty("hasLogo").GetBoolean());
    }
}
