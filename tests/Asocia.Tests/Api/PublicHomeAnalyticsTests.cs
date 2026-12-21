using System.Net;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

public sealed class PublicHomeAnalyticsTests
{
    private const string ScriptUrl = "https://umami.example.org/script.js";
    private const string WebsiteId = "3f6b21a4-36f2-4f92-a0f9-8b4c6e13b27d";

    [Fact]
    public async Task Home_WithoutAnalyticsConfiguration_ServesUnchangedIndex()
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(TestWebRoot.IndexHtml, html);
        Assert.DoesNotContain("data-website-id", html);
    }

    [Fact]
    public async Task Home_WithValidAnalyticsConfiguration_InjectsBothScriptsBeforeClosingHead()
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, ScriptUrl, WebsiteId);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        var html = await response.Content.ReadAsStringAsync();
        var beforeSend = html.IndexOf("window.asociaUmamiBeforeSend", StringComparison.Ordinal);
        var umamiScript = html.IndexOf(
            $"<script defer src=\"{ScriptUrl}\"", StringComparison.Ordinal);
        var closingHead = html.IndexOf("</head>", StringComparison.Ordinal);
        Assert.True(beforeSend >= 0, "Falta el script inline de beforeSend.");
        Assert.True(umamiScript > beforeSend, "El script de Umami tiene que ir despues de beforeSend.");
        Assert.True(closingHead > umamiScript, "Los dos scripts tienen que ir antes de </head>.");
        Assert.Contains($"data-website-id=\"{WebsiteId}\"", html);
        Assert.Contains("data-before-send=\"asociaUmamiBeforeSend\"", html);
        Assert.Contains("data-do-not-track=\"true\"", html);
    }

    [Fact]
    public async Task App_WithValidAnalyticsConfiguration_NeverInjectsScripts()
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, ScriptUrl, WebsiteId);

        foreach (var path in new[] { "/app/", "/app/socios" })
        {
            var response = await fixture.Client.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Equal(TestWebRoot.IndexHtml, html);
            Assert.DoesNotContain("data-website-id", html);
            Assert.DoesNotContain("asociaUmamiBeforeSend", html);
        }
    }

    [Fact]
    public async Task Home_WithAnalyticsConfigurationAndPublicHomeDisabled_StillRedirectsToApp()
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, ScriptUrl, WebsiteId);
        await SetPublicHomeEnabledAsync(fixture, false);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/app/", response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("http://umami.example.org/script.js", WebsiteId)]
    [InlineData("not-an-absolute-url", WebsiteId)]
    [InlineData(ScriptUrl, "not-a-guid")]
    public async Task Home_WithInvalidAnalyticsConfiguration_DoesNotInjectScripts(
        string scriptUrl,
        string websiteId)
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, scriptUrl, websiteId);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(TestWebRoot.IndexHtml, html);
        Assert.DoesNotContain("data-website-id", html);
    }

    [Theory]
    [InlineData(ScriptUrl, null)]
    [InlineData(null, WebsiteId)]
    public async Task Home_WithIncompleteAnalyticsConfiguration_DoesNotInjectScripts(
        string? scriptUrl,
        string? websiteId)
    {
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, scriptUrl, websiteId);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("data-website-id", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Home_WithLocalhostHttpAnalytics_AllowsLocalDevelopment()
    {
        const string localhostUrl = "http://localhost:3000/script.js";
        using var webRoot = new TestWebRoot();
        using var fixture = CreateFixture(webRoot, localhostUrl, WebsiteId);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains($"<script defer src=\"{localhostUrl}\"", html);
        Assert.Contains($"data-website-id=\"{WebsiteId}\"", html);
    }

    [Fact]
    public void BuildUmamiScripts_HtmlEncodesAttributeValues()
    {
        const string maliciousUrl =
            "https://umami.example.org/script.js?value=\"><script>alert('url')</script>&x=1";
        const string maliciousId = "\"><script>alert('id')</script>";

        var scripts = WebAppEndpoints.BuildUmamiScripts(maliciousUrl, maliciousId);

        Assert.Contains("value=&quot;&gt;&lt;script&gt;", scripts);
        Assert.Contains("&amp;x=1", scripts);
        Assert.Contains("data-website-id=\"&quot;&gt;&lt;script&gt;", scripts);
        Assert.DoesNotContain(maliciousUrl, scripts);
        Assert.DoesNotContain(maliciousId, scripts);
        Assert.DoesNotContain("\"><script>alert", scripts);
    }

    [Theory]
    [InlineData("https://web.example/app", true)]
    [InlineData("https://web.example/app/socios", true)]
    [InlineData("/app", true)]
    [InlineData("/app/socios", true)]
    [InlineData("https://web.example/noticias", false)]
    [InlineData("/noticias", false)]
    public void BuildUmamiScripts_BeforeSendUsesPathnameForAbsoluteAndRelativeUrls(
        string payloadUrl,
        bool shouldExclude)
    {
        var scripts = WebAppEndpoints.BuildUmamiScripts(ScriptUrl, WebsiteId);

        // Sin un runtime de JavaScript en los tests, los casos comprueban las
        // rutas que representan y el texto exacto que las resolvera en Umami.
        var path = new Uri(new Uri("https://web.example/"), payloadUrl).AbsolutePath;
        var isAppPath = path == "/app" || path.StartsWith("/app/", StringComparison.Ordinal);
        Assert.Equal(shouldExclude, isAppPath);
        Assert.Contains("new URL(payload.url, window.location.href).pathname", scripts);
        Assert.Contains("path === '/app'", scripts);
        Assert.Contains("path.startsWith('/app/')", scripts);
        Assert.Contains("return false", scripts);
        Assert.Contains("return payload", scripts);
    }

    [Fact]
    public void BuildUmamiScripts_BeforeSendFallsBackToCurrentPathAndFailsClosed()
    {
        var scripts = WebAppEndpoints.BuildUmamiScripts(ScriptUrl, WebsiteId);

        Assert.Contains("try {", scripts);
        Assert.Contains("payload.url ? new URL(payload.url, window.location.href).pathname", scripts);
        Assert.Contains(": window.location.pathname;", scripts);
        Assert.Contains("catch { return false; }", scripts);
    }

    private static ApiFixture CreateFixture(
        TestWebRoot webRoot,
        string? scriptUrl = null,
        string? websiteId = null) =>
        new(configureBuilder: builder =>
        {
            builder.UseWebRoot(webRoot.Path);
            if (scriptUrl is not null)
            {
                builder.UseSetting("Asocia:Analytics:UmamiScriptUrl", scriptUrl);
            }

            if (websiteId is not null)
            {
                builder.UseSetting("Asocia:Analytics:UmamiWebsiteId", websiteId);
            }
        });

    private static async Task SetPublicHomeEnabledAsync(ApiFixture fixture, bool enabled)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.PublicHomeEnabled = enabled;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    private sealed class TestWebRoot : IDisposable
    {
        internal const string IndexHtml =
            "<!doctype html><html><head><title>Asocia</title></head>" +
            "<body><div id=\"root\"></div></body></html>";

        internal TestWebRoot()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "asocia-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(System.IO.Path.Combine(Path, "app"));
            File.WriteAllText(System.IO.Path.Combine(Path, "app", "index.html"), IndexHtml);
        }

        internal string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
