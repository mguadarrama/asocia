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
                services.AddSingleton(new NavigationItem("/__test/admin", typeof(TestNavText), TextKey, Policies.Admin, 10))));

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

    private static HttpRequestMessage HomeRequest(int? memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        if (memberId.HasValue)
        {
            request.Headers.Add(TestAuth.MemberHeader, memberId.Value.ToString());
        }

        return request;
    }

    [Fact]
    public async Task AdminMenuItem_Hidden_FromMemberWithoutRoles()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services);

        var html = await (await client.SendAsync(HomeRequest(memberId))).Content.ReadAsStringAsync();

        Assert.DoesNotContain(TextKey, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminMenuItem_Visible_ToAdmin()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services, AppRole.Admin);

        var html = await (await client.SendAsync(HomeRequest(memberId))).Content.ReadAsStringAsync();

        Assert.Contains(TextKey, html, StringComparison.Ordinal);
    }
}
