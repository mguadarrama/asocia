using System.Net;
using System.Text.Json;

namespace Asocia.Tests.Api;

// El token antiforgery va por cabecera (X-XSRF-TOKEN) en todas las
// peticiones que cambian datos de /api.
public sealed class ApiCsrfTests
{
    [Fact]
    public async Task Csrf_ReturnsToken()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/auth/csrf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("token").GetString()));
    }

    [Fact]
    public async Task Post_WithoutToken_Returns400CsrfInvalid()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "socia@example.org" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("csrf.invalid", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Post_WithToken_IsAccepted()
    {
        using var fixture = new ApiFixture();
        var token = await fixture.GetCsrfTokenAsync();

        var response = await fixture.PostJsonAsync(
            "/api/v1/auth/login-link", new { email = "socia@example.org" }, token);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task Get_DoesNotNeedToken()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/settings/public");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
