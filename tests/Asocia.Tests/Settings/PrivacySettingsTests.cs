using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Settings.Support;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// Plazo de conservación: candidatos del plazo configurado, contador del
// menú y edición del plazo en Ajustes → Configuración.
public sealed class PrivacySettingsTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<int> AddMemberAsync(
        IServiceProvider services,
        AppRole? role = null,
        string firstName = "Jordi",
        string lastName = "Vila Roca",
        DateOnly? joinedOn = null,
        DateOnly? leftOn = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName, joinedOn: joinedOn);
        member.LeftOn = leftOn;
        if (leftOn.HasValue)
        {
            member.LeaveReason = LeaveReason.Voluntary;
        }

        db.Members.Add(member);
        await db.SaveChangesAsync();
        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    private static async Task SetAnonymizeAfterYearsAsync(IServiceProvider services, int? years)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = years;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    private static HttpRequestMessage Get(string url, int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    [Fact]
    public async Task Privacy_ListsOnlyMembersBeyondTheConfiguredYears_AndBadgeMatches()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await AddMemberAsync(
            factory.Services, firstName: "Antiga", lastName: "Baixa Cas",
            joinedOn: today.AddYears(-5), leftOn: today.AddYears(-3).AddDays(-1));
        await AddMemberAsync(
            factory.Services, firstName: "Recent", lastName: "Baixa Cas",
            joinedOn: today.AddYears(-2), leftOn: today.AddYears(-1));
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        var page = await client.SendAsync(Get("/Settings/Privacy", adminId));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(page);
        Assert.Contains("Antiga Baixa Cas", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Recent Baixa Cas", html, StringComparison.Ordinal);

        var home = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Index", adminId)));
        var link = home.IndexOf("href=\"/Settings/Privacy\"", StringComparison.Ordinal);
        Assert.True(link >= 0, "Falta la entrada Privacidad en el menú.");
        var fragment = home[link..Math.Min(home.Length, link + 350)];
        Assert.Contains(">1</span>", fragment, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Privacy_WithRetentionDisabled_ShowsNoCandidates()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await AddMemberAsync(
            factory.Services, firstName: "Antiga", lastName: "Baixa Cas",
            joinedOn: today.AddYears(-5), leftOn: today.AddYears(-3));
        await SetAnonymizeAfterYearsAsync(factory.Services, null);

        var html = await SettingsHttp.ReadHtmlAsync(
            await client.SendAsync(Get("/Settings/Privacy", adminId)));

        Assert.Contains("plazo de conservación está desactivado", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Antiga Baixa Cas", html, StringComparison.Ordinal);
        Assert.DoesNotContain("nav-link__badge", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Privacy_SecretaryGetsForbidden()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await AddMemberAsync(factory.Services, AppRole.Secretary);

        var response = await client.SendAsync(Get("/Settings/Privacy", secretaryId));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AssociationPage_SavesAnonymizeAfterYears()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var adminId = await AddMemberAsync(factory.Services, AppRole.Admin);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var fields = new Dictionary<string, string>
        {
            ["Input.Name"] = "Asocia",
            ["Input.DefaultCulture"] = "es",
            ["Input.TimeZoneId"] = "Europe/Madrid",
            ["Input.AnonymizeAfterYears"] = "2",
        };
        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Association",
            adminId,
            tokens,
            new FormUrlEncodedContent(new Dictionary<string, string>(fields)
            {
                ["__RequestVerificationToken"] = tokens.Token,
            })));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(2, (await db.AssociationSettings.SingleAsync()).AnonymizeAfterYears);
    }
}
