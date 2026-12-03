using System.Net;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Auth;

// Con autenticacion real la app usa su cookie: sin sesion, una pagina con
// Policies.Member redirige al login de React (/app/login). Por defecto todo
// sigue con el esquema de test (cabecera X-Test-Member).
public sealed class RealAuthenticationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private sealed class MemberEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
                endpoints.MapGet("/__test/member", () => Results.Ok("ok"))
                    .RequireAuthorization(Policies.Member));
        };
    }

    private WebApplicationFactory<Program> CreateFactory(bool realAuth) =>
        new AsociaWebFactory(_data.Path) { UseRealAuthentication = realAuth }
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<IStartupFilter, MemberEndpointFilter>()));

    private static async Task<int> AddMemberAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
    }

    [Fact]
    public async Task RealAuthentication_WithoutCookie_RedirectsToLogin()
    {
        using var factory = CreateFactory(realAuth: true);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/__test/member");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app/login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task RealAuthentication_TestHeaderIsIgnored_RedirectsToLogin()
    {
        using var factory = CreateFactory(realAuth: true);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var memberId = await AddMemberAsync(factory.Services);

        var request = new HttpRequestMessage(HttpMethod.Get, "/__test/member");
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app/login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task DefaultAuthentication_TestHeader_StillWorks()
    {
        using var factory = CreateFactory(realAuth: false);
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services);

        var request = new HttpRequestMessage(HttpMethod.Get, "/__test/member");
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
