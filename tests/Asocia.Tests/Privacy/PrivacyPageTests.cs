using Asocia.Web.Pages;
using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Auth;
using Asocia.Tests.Settings.Support;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Privacy;

// Aviso de privacidad público: texto por defecto, texto propio codificado,
// enlace en el pie y en la invitación, y acceso sin login.
public sealed class PrivacyPageTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static HttpRequestMessage Get(string url, int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    private static async Task<int> AddAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(member.Id, AppRole.Admin));
        await db.SaveChangesAsync();
        return member.Id;
    }

    private static async Task SetAssociationAsync(
        IServiceProvider services, string name, string? contactEmail = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            db.AssociationSettings.Add(settings);
        }

        settings.Name = name;
        settings.ContactEmail = contactEmail;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    [Fact]
    public async Task Privacy_IsPublic_AndShowsDefaultTextWithAssociationName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SetAssociationAsync(factory.Services, "Colla Inventada");

        var response = await client.GetAsync("/Privacy");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("La asociación Colla Inventada", html, StringComparison.Ordinal);
        Assert.Contains("Agencia Española de Protección de Datos", html, StringComparison.Ordinal);
        Assert.Contains("cookies técnicas", html, StringComparison.Ordinal);
        Assert.Contains("la Junta Directiva", html, StringComparison.Ordinal);
        Assert.Contains("proveedor de servicios de email", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Footer_HasPrivacyLink_OnAllPages()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var client = factory.CreateClient();

        var html = await SettingsHttp.ReadHtmlAsync(await client.GetAsync("/Index"));

        Assert.Contains("href=\"/Privacy\"", html, StringComparison.Ordinal);
        Assert.Contains("Privacidad", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomNotice_IsShown_AndHtmlIsEncoded()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddAdminAsync(factory.Services);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Privacy", adminId);

        var notice = "Aviso <b>inventado</b>\n\nSegundo parrafo inventado.";
        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Privacy?handler=SaveNotice",
            adminId,
            tokens,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.PrivacyNotice"] = notice,
                ["__RequestVerificationToken"] = tokens.Token,
            })));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        // El editor vuelve a cargar el texto guardado.
        var editor = await SettingsHttp.ReadHtmlAsync(
            await client.SendAsync(Get("/Settings/Privacy", adminId)));
        Assert.Contains("Aviso <b>inventado</b>", editor, StringComparison.Ordinal);

        using var anonymous = factory.CreateClient();
        var response = await anonymous.GetAsync("/Privacy");
        var raw = await response.Content.ReadAsStringAsync();

        Assert.Contains("Aviso &lt;b&gt;inventado&lt;/b&gt;", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>inventado</b>", raw, StringComparison.Ordinal);
        Assert.Contains("Segundo parrafo inventado.", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvitationEmail_IncludesPrivacyLink()
    {
        using var factory = new AsociaWebFactory(_data.Path)
            .WithWebHostBuilder(builder => builder.UseSetting(
                "Auth:PublicBaseUrl", "https://associacio.example"));
        factory.CreateClient();
        var memberId = await AddAdminAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var invitations = scope.ServiceProvider.GetRequiredService<IMemberInvitationService>();
            Assert.True(await invitations.InviteAsync(memberId));
        }

        using var check = factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages.OrderByDescending(m => m.Id).FirstAsync();
        var html = AuthFixture.DecryptBody(factory.Services, row.HtmlBody);
        Assert.Contains("https://associacio.example/Privacy", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrivacySettings_SecretaryGetsForbidden()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = TestData.Member();
            db.Members.Add(member);
            await db.SaveChangesAsync();
            db.MemberRoles.Add(TestData.Role(member.Id, AppRole.Secretary));
            await db.SaveChangesAsync();

            using var request = new HttpRequestMessage(HttpMethod.Get, "/Settings/Privacy");
            request.Headers.Add(TestAuth.MemberHeader, member.Id.ToString());
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Privacy_DoesNotExposeContactEmail_AndIsNotIndexable()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SetAssociationAsync(factory.Services, "Colla Inventada", "contacte@colla-inventada.test");

        var html = await SettingsHttp.ReadHtmlAsync(await client.GetAsync("/Privacy"));

        // El email no aparece en claro en el HTML: va al revés en data-* y
        // con «[arroba]» como texto para quien no tenga JavaScript.
        Assert.DoesNotContain("contacte@colla-inventada.test", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mailto:", html, StringComparison.Ordinal);
        Assert.Contains("data-u=\"etcatnoc\"", html, StringComparison.Ordinal);
        Assert.Contains("data-d=\"tset.adatnevni-alloc\"", html, StringComparison.Ordinal);
        Assert.Contains("contacte [arroba] colla-inventada [punto] test", html, StringComparison.Ordinal);
        Assert.Contains("protected-email.js", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex, nofollow\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void SplitEmails_SeparatesTextAndEmails()
    {
        var segments = PrivacyModel.SplitEmails("Escribe a a.b@c.org o a x@y.es.");

        Assert.Collection(
            segments,
            s => Assert.Equal("Escribe a ", s.Text),
            s => Assert.Equal(("a.b", "c.org"), (s.User, s.Domain)),
            s => Assert.Equal(" o a ", s.Text),
            s => Assert.Equal(("x", "y.es"), (s.User, s.Domain)),
            s => Assert.Equal(".", s.Text));
    }
}
