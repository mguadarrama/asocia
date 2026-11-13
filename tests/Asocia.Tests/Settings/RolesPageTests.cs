using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Settings.Support;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

public sealed class RolesPageTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static async Task<int> AddMemberAsync(
        IServiceProvider services,
        AppRole[]? roles = null,
        string firstName = "Marta",
        string lastName = "Puig Soler")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        foreach (var role in roles ?? [])
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    private static HttpRequestMessage Get(string url, int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    private static FormUrlEncodedContent Form(SettingsHttp.PageTokens tokens, int memberId, params string[] roles)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            new("MemberId", memberId.ToString()),
            new("__RequestVerificationToken", tokens.Token),
        };
        fields.AddRange(roles.Select(role => new KeyValuePair<string, string>("SelectedRoles", role)));
        return new FormUrlEncodedContent(fields);
    }

    [Fact]
    public async Task Admin_CanViewRolesPage()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin]);

        var response = await client.SendAsync(Get("/Settings/Roles", adminId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("Buscar socio", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeRoles_UpdatesSecurityStamp_AndAddsHistory()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var martaId = await AddMemberAsync(factory.Services);

        string stampBefore;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            stampBefore = (await db.Members.FindAsync(martaId))!.SecurityStamp;
        }

        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Roles", adminId);
        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Roles", adminId, tokens, Form(tokens, martaId, nameof(AppRole.Treasurer))));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var marta = (await db.Members.FindAsync(martaId))!;
            Assert.NotEqual(stampBefore, marta.SecurityStamp);
            Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == martaId && r.Role == AppRole.Treasurer));
            var entry = await db.MemberHistoryEntries
                .Where(e => e.MemberId == martaId && e.Kind == MemberHistoryKind.RolesChanged)
                .SingleOrDefaultAsync();
            Assert.NotNull(entry);
            Assert.Equal(adminId, entry.ByMemberId);
        }
    }

    [Fact]
    public async Task CannotRemoveAdmin_FromLastAdministrator()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin]);

        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Roles", adminId);
        var response = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Roles", adminId, tokens, Form(tokens, adminId)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("último administrador", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == adminId && r.Role == AppRole.Admin));
    }

    [Fact]
    public async Task CanRemoveAdmin_WhenAnotherAdminExists()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var secondId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Anna", "Roig Ferrer");

        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Roles", adminId);
        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Roles", adminId, tokens, Form(tokens, secondId, nameof(AppRole.Secretary))));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == secondId && r.Role == AppRole.Admin));
        Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == secondId && r.Role == AppRole.Secretary));
    }

    [Fact]
    public async Task RolesPage_RendersCheckedOnlyAssignedRoles()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        await AddMemberAsync(factory.Services, [AppRole.Secretary], "Pau", "Sans Vila");

        var html = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Settings/Roles", adminId)));

        Assert.Contains("value=\"Secretary\" checked=\"checked\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("value=\"Treasurer\" checked", html, StringComparison.Ordinal);
        Assert.Contains("value=\"Treasurer\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_FindsByNameNumberOrEmail()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var martaId = await AddMemberAsync(factory.Services, [AppRole.Treasurer]);
        await AddMemberAsync(factory.Services, [], "Pau", "Sans Vila");

        int martaNumber;
        string martaEmail;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var marta = (await db.Members.FindAsync(martaId))!;
            martaNumber = marta.MemberNumber;
            martaEmail = marta.Email!;
        }

        // Sin búsqueda solo salen los socios con algún rol.
        var plain = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Settings/Roles", adminId)));
        Assert.Contains("Jordi Vidal Rius", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("Pau Sans Vila", plain, StringComparison.Ordinal);

        var withSearch = await SettingsHttp.ReadHtmlAsync(
            await client.SendAsync(Get("/Settings/Roles?q=" + Uri.EscapeDataString("sans"), adminId)));
        Assert.Contains("Pau Sans Vila", withSearch, StringComparison.Ordinal);

        foreach (var query in new[] { "marta", "MARTA", martaNumber.ToString(), martaEmail })
        {
            var html = await SettingsHttp.ReadHtmlAsync(
                await client.SendAsync(Get("/Settings/Roles?q=" + Uri.EscapeDataString(query), adminId)));
            Assert.Contains("Marta Puig Soler", html, StringComparison.Ordinal);
        }

        var missing = await SettingsHttp.ReadHtmlAsync(
            await client.SendAsync(Get("/Settings/Roles?q=" + Uri.EscapeDataString("nadie-inexistente"), adminId)));
        Assert.Contains("Ningún socio coincide", missing, StringComparison.Ordinal);
    }
}



