using System.Net;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api;

// La app de React vive en wwwroot/app: index.html para cualquier ruta de
// React Router (sin cache) y assets con hash (con cache larga). Sin
// index.html, 404.
//
// Cada test monta su propio wwwroot temporal (UseWebRoot) para no depender de
// si src/Asocia.Web/wwwroot/app esta compilado: tras "npm run build" ese
// index.html existe y el test de 404 recibiria 200 (tarea 204).
public sealed class ApiWebAppTests
{
    [Fact]
    public async Task App_WithoutIndexHtml_Returns404()
    {
        // wwwroot vacio: el caso de un despliegue sin el cliente compilado.
        var webRoot = NewWebRoot();

        try
        {
            using var fixture = new ApiFixture(
                configureBuilder: builder => builder.UseWebRoot(webRoot));

            var app = await fixture.Client.GetAsync("/app");
            var route = await fixture.Client.GetAsync("/app/socios");

            Assert.Equal(HttpStatusCode.NotFound, app.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, route.StatusCode);
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Fact]
    public async Task App_WithIndexHtml_ServesSpa_AndCachesAssetsDifferently()
    {
        var webRoot = NewWebRoot();
        Directory.CreateDirectory(Path.Combine(webRoot, "app", "assets"));
        await File.WriteAllTextAsync(
            Path.Combine(webRoot, "app", "index.html"),
            "<!doctype html><title>Asocia</title><div id=\"root\"></div>");
        await File.WriteAllTextAsync(
            Path.Combine(webRoot, "app", "assets", "app-1234.js"), "console.log('asocia');");

        try
        {
            using var fixture = new ApiFixture(
                configureBuilder: builder => builder.UseWebRoot(webRoot));

            var index = await fixture.Client.GetAsync("/app");
            var route = await fixture.Client.GetAsync("/app/socios");
            var asset = await fixture.Client.GetAsync("/app/assets/app-1234.js");

            Assert.Equal(HttpStatusCode.OK, index.StatusCode);
            Assert.Equal("text/html", index.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Asocia", await index.Content.ReadAsStringAsync());
            Assert.Equal("no-cache", index.Headers.CacheControl?.ToString());

            Assert.Equal(HttpStatusCode.OK, route.StatusCode);
            Assert.Contains("Asocia", await route.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
            Assert.Contains("max-age=31536000", asset.Headers.CacheControl?.ToString());
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    // La portada pública sustituye a la redirección de "/" a /app. Con el
    // interruptor encendido se sirve el mismo index.html (sin caché); con el
    // interruptor apagado, "/" vuelve a llevar a la intranet.
    [Fact]
    public async Task Home_WithPublicHomeEnabled_ServesIndexWithoutCache_AndKeepsAppAndApi()
    {
        var webRoot = NewWebRoot();
        Directory.CreateDirectory(Path.Combine(webRoot, "app"));
        await File.WriteAllTextAsync(
            Path.Combine(webRoot, "app", "index.html"),
            "<!doctype html><title>Asocia</title><div id=\"root\"></div>");

        try
        {
            using var fixture = new ApiFixture(
                configureBuilder: builder => builder.UseWebRoot(webRoot));

            var home = await fixture.Client.GetAsync("/");

            Assert.Equal(HttpStatusCode.OK, home.StatusCode);
            Assert.Equal("text/html", home.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Asocia", await home.Content.ReadAsStringAsync());
            Assert.Equal("no-cache", home.Headers.CacheControl?.ToString());

            // Servir la portada no puede romper /app ni /api.
            var app = await fixture.Client.GetAsync("/app");
            Assert.Equal(HttpStatusCode.OK, app.StatusCode);
            var api = await fixture.Client.GetAsync("/api/v1/settings/public");
            Assert.Equal(HttpStatusCode.OK, api.StatusCode);
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Home_WithPublicHomeDisabled_RedirectsToReactApp()
    {
        using var fixture = new ApiFixture();
        await SetPublicHomeEnabledAsync(fixture, false);

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/app/", response.Headers.Location?.ToString());
    }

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

        // El proveedor de ajustes es un singleton con caché: si ya se leyó,
        // hay que invalidarla para que "/" vea el cambio.
        scope.ServiceProvider
            .GetRequiredService<IAssociationSettingsProvider>()
            .Invalidate();
    }

    private static string NewWebRoot()
    {
        var webRoot = Path.Combine(Path.GetTempPath(), "asocia-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(webRoot);
        return webRoot;
    }
}
