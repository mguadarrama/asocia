using System.Net;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// /api no redirige nunca a /Auth/Login: sin sesion, 401 con codigo; con
// sesion pero sin el permiso, 403 con codigo.
public sealed class ApiAuthorizationTests
{
    // Endpoint solo de test con una politica mas estricta que Member, para
    // comprobar el 403 sin depender de la API de un modulo real.
    private sealed class AdminEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
                endpoints.MapGet("/api/v1/__test/admin", () => Results.Ok("ok"))
                    .RequireAuthorization(Policies.Admin));
        };
    }

    private static ApiFixture CreateFixture() =>
        new(configureServices: services =>
            services.AddSingleton<IStartupFilter, AdminEndpointFilter>());

    [Fact]
    public async Task Me_WithoutSession_Returns401ProblemDetails_NotRedirect()
    {
        using var fixture = CreateFixture();

        var response = await fixture.Client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(401, problem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Me_WithSession_ReturnsMember()
    {
        using var fixture = CreateFixture();
        var member = await fixture.AddMemberAsync(role: Asocia.Core.Members.AppRole.Secretary);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(member.Id, body.RootElement.GetProperty("memberId").GetInt32());
        Assert.Equal(member.FullName, body.RootElement.GetProperty("displayName").GetString());
        Assert.Equal(member.Email, body.RootElement.GetProperty("email").GetString());
        Assert.Equal("Secretary", body.RootElement.GetProperty("roles")[0].GetString());
        Assert.False(body.RootElement.GetProperty("isSystemAccount").GetBoolean());
    }

    [Fact]
    public async Task RestrictedEndpoint_WithoutPermission_Returns403ProblemDetails()
    {
        using var fixture = CreateFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/__test/admin");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(403, problem.RootElement.GetProperty("status").GetInt32());
    }
}
