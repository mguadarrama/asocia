using System.Net;
using Asocia.Core.Members;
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

public sealed class PolicyTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private sealed class TreasuryEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
                endpoints.MapGet("/__test/treasury", () => Results.Ok("ok"))
                    .RequireAuthorization(Policies.Treasury));
        };
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new AsociaWebFactory(_data.Path).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter, TreasuryEndpointFilter>()));

    private static async Task<int> AddMemberAsync(IServiceProvider services, AppRole? role = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    private static HttpRequestMessage TreasuryRequest(int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/__test/treasury");
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    [Fact]
    public async Task TreasuryEndpoint_WithoutRoles_ReturnsForbidden()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services);

        var response = await client.SendAsync(TreasuryRequest(memberId));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task TreasuryEndpoint_WithTreasurerRole_ReturnsOk()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await client.SendAsync(TreasuryRequest(memberId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
