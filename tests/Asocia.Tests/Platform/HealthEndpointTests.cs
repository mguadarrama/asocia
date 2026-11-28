using System.Net;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Asocia.Tests.Platform;

// /health es el sondeo que usan Docker (HEALTHCHECK) y Caddy. Tiene que ser
// anonimo, barato y sin datos: solo Healthy o Unhealthy.
public sealed class HealthEndpointTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose()
    {
        _data.Dispose();
    }

    [Fact]
    public async Task Get_ReturnsHealthy_WithoutAuthentication()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var body = (await response.Content.ReadAsStringAsync()).Trim();
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task Get_WithRealAuthentication_DoesNotRedirectToLogin()
    {
        // Con la autenticacion real y sin sesion, una pagina protegida
        // responde 302 al login. /health tiene que responder 200 igual.
        using var factory = new AsociaWebFactory(_data.Path) { UseRealAuthentication = true };
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }
}
