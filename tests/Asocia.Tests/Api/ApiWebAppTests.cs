using System.Net;
using Microsoft.AspNetCore.Hosting;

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

    [Fact]
    public async Task Home_RedirectsToReactApp()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/app/", response.Headers.Location?.ToString());
    }

    private static string NewWebRoot()
    {
        var webRoot = Path.Combine(Path.GetTempPath(), "asocia-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(webRoot);
        return webRoot;
    }
}
