using System.Net;
using System.Text.Json;
using Asocia.Core.Members;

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
