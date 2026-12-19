using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Public;

// El contacto de la portada ya no viaja con "/public/home": se pide con
// POST a "/public/contact/reveal". Es anonimo, sin antiforgery, con
// Cache-Control: no-store, 404 si la portada esta apagada y 429 con codigo
// al pasar el limite por IP.
public sealed class PublicContactRevealApiTests
{
    private const string RevealPath = "/api/v1/public/contact/reveal";

    [Fact]
    public async Task Reveal_WithoutCsrf_ReturnsContactAndNoStore()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);
        await SavePublicHomeAsync(client, phone: "600000000");

        // Sin cabecera X-XSRF-TOKEN: el POST no lleva antiforgery.
        var response = await fixture.Client.PostAsync(RevealPath, content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var body = await ReadJsonAsync(response);
        Assert.Equal("contacte@example.org", body.RootElement.GetProperty("email").GetString());
        Assert.Equal("600000000", body.RootElement.GetProperty("phone").GetString());
    }

    [Fact]
    public async Task Reveal_WithPublicHomeDisabled_Returns404WithCode()
    {
        using var fixture = new ApiFixture();
        await SetPublicHomeEnabledAsync(fixture, false);

        var response = await fixture.Client.PostAsync(RevealPath, content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("public.home_disabled", problem.RootElement.GetProperty("code").GetString());
        // Un 404 no se queda en cache como si fuera la respuesta buena.
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Reveal_OverTheLimit_Returns429WithCode()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);
        await SavePublicHomeAsync(client, phone: "600000000");

        HttpResponseMessage? response = null;
        for (var i = 0; i < 11; i++)
        {
            response = await fixture.Client.PostAsync(RevealPath, content: null);
        }

        Assert.NotNull(response);
        Assert.Equal(HttpStatusCode.TooManyRequests, response!.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("public.rate_limited", problem.RootElement.GetProperty("code").GetString());
    }

    // Lo mismo que en el enlace magico (issue #1): con
    // Asocia:ClientIpHeader rellena, cada IP de detras del tunnel tiene su
    // propio contador y agotar una no bloquea a otra.
    [Fact]
    public async Task Reveal_ClientIpHeader_DifferentIpsHaveSeparateLimits()
    {
        using var fixture = new ApiFixture(
            configureBuilder: builder =>
            {
                builder.UseSetting("Asocia:BehindProxy", "true");
                builder.UseSetting("Asocia:ClientIpHeader", "CF-Connecting-IP");
            });
        using var client = await AdminClientAsync(fixture);
        await SavePublicHomeAsync(client, phone: "600000000");

        for (var i = 0; i < 10; i++)
        {
            var ok = await RevealAsync(fixture, "198.51.100.10");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        var exhausted = await RevealAsync(fixture, "198.51.100.10");
        Assert.Equal(HttpStatusCode.TooManyRequests, exhausted.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(exhausted);
        Assert.Equal("public.rate_limited", problem.RootElement.GetProperty("code").GetString());

        var otherIp = await RevealAsync(fixture, "198.51.100.11");
        Assert.Equal(HttpStatusCode.OK, otherIp.StatusCode);
    }

    private static async Task<HttpResponseMessage> RevealAsync(ApiFixture fixture, string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, RevealPath);
        request.Headers.Add("CF-Connecting-IP", clientIp);
        return await fixture.Client.SendAsync(request);
    }

    private static async Task<HttpClient> AdminClientAsync(ApiFixture fixture)
    {
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        return fixture.AuthenticatedClient(admin.Id);
    }

    private static async Task SavePublicHomeAsync(HttpClient client, string? phone)
    {
        var csrf = await GetCsrfAsync(client);
        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            new
            {
                name = "Associació Inventada",
                shortName = "Inventada",
                contactEmail = "contacte@example.org",
                defaultCulture = "es",
                timeZoneId = "Europe/Madrid",
                publicHomeEnabled = true,
                publicPhone = phone,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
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

        // El proveedor de ajustes es un singleton con cache: hay que
        // invalidarla para que el endpoint vea el cambio.
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }
}
