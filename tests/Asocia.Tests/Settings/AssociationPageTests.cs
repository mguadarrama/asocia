using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Settings.Support;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

public sealed class AssociationPageTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static async Task<int> AddMemberAsync(IServiceProvider services, AppRole? role = null, string firstName = "Jordi", string lastName = "Vidal Rius")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    private static HttpRequestMessage Get(string url, int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    private static FormUrlEncodedContent Form(SettingsHttp.PageTokens tokens, Dictionary<string, string> fields)
    {
        var all = new Dictionary<string, string>(fields)
        {
            ["__RequestVerificationToken"] = tokens.Token,
        };
        return new FormUrlEncodedContent(all);
    }

    [Fact]
    public async Task Admin_CanViewAssociationPage()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);

        var response = await client.SendAsync(Get("/Settings/Association", adminId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("Configuración de la asociación", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonAdmin_GetsForbidden_OnAssociationAndRoles()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var memberId = await AddMemberAsync(factory.Services);

        foreach (var url in new[] { "/Settings/Association", "/Settings/Roles" })
        {
            var response = await client.SendAsync(Get(url, memberId));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Menu_ShowsSettingsEntries_OnlyToAdmin()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var plainId = await AddMemberAsync(factory.Services, firstName: "Anna", lastName: "Roig Ferrer");

        var adminHtml = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Index", adminId)));
        Assert.Contains("Configuración", adminHtml, StringComparison.Ordinal);
        Assert.Contains("/Settings/Roles", adminHtml, StringComparison.Ordinal);

        var plainHtml = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Index", plainId)));
        Assert.DoesNotContain("Configuración", plainHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("/Settings/Roles", plainHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateName_AppearsInHeader()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var fields = new Dictionary<string, string>
        {
            ["Input.Name"] = "Colla Inventada de Proves",
            ["Input.DefaultCulture"] = "es",
            ["Input.TimeZoneId"] = "Europe/Madrid",
        };
        var post = await client.SendAsync(SettingsHttp.Post("/Settings/Association", adminId, tokens, Form(tokens, fields)));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        var home = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Index", adminId)));
        Assert.Contains("association-brand", home, StringComparison.Ordinal);
        Assert.Contains("Colla Inventada de Proves", home, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DefaultCultureCa_UsedWithoutCookie()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var fields = new Dictionary<string, string>
        {
            ["Input.Name"] = "Asocia",
            ["Input.DefaultCulture"] = "ca",
            ["Input.TimeZoneId"] = "Europe/Madrid",
        };
        var post = await client.SendAsync(SettingsHttp.Post("/Settings/Association", adminId, tokens, Form(tokens, fields)));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        // Cliente nuevo: sin cookie de idioma, pero autenticado.
        using var plain = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var home = await SettingsHttp.ReadHtmlAsync(await plain.SendAsync(Get("/Index", adminId)));
        Assert.Contains("Saldo del banc", home, StringComparison.Ordinal);
        Assert.DoesNotContain("Saldo del banco", home, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeZones_EuropeMadridIsFirstOption()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);

        var html = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Settings/Association", adminId)));

        var madrid = html.IndexOf("value=\"Europe/Madrid\"", StringComparison.Ordinal);
        Assert.True(madrid >= 0, "Falta la opción Europe/Madrid.");
        var nextOption = html.IndexOf("<option", madrid + 1, StringComparison.Ordinal);
        Assert.True(nextOption > madrid, "Europe/Madrid debería ser la primera opción.");
    }

    [Fact]
    public async Task EmptyName_IsRejected()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var fields = new Dictionary<string, string>
        {
            ["Input.Name"] = "   ",
            ["Input.DefaultCulture"] = "es",
            ["Input.TimeZoneId"] = "Europe/Madrid",
        };
        var response = await client.SendAsync(SettingsHttp.Post("/Settings/Association", adminId, tokens, Form(tokens, fields)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("es obligatorio", html, StringComparison.Ordinal);
    }
}



