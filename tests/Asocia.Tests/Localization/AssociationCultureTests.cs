using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Asocia.Tests.Localization;

public sealed class AssociationCultureTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private WebApplicationFactory<Program> CreateFactory(string defaultCulture) =>
        new AsociaWebFactory(_data.Path).WithWebHostBuilder(builder =>
            builder.UseSetting("Asocia:DefaultCulture", defaultCulture));

    [Fact]
    public async Task WithoutCookie_AcceptLanguageSpanish_UsesAssociationDefaultCulture()
    {
        using var factory = CreateFactory("ca");
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/Index");
        request.Headers.Add("Accept-Language", "es");

        var html = await (await client.SendAsync(request)).Content.ReadAsStringAsync();

        Assert.Contains("Et donem la benvinguda a Asocia", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Te damos la bienvenida a Asocia", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithSpanishCookie_UsesCookieOverAssociationDefault()
    {
        using var factory = CreateFactory("ca");
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/Index");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=es|uic=es");
        request.Headers.Add("Accept-Language", "ca");

        var html = await (await client.SendAsync(request)).Content.ReadAsStringAsync();

        Assert.Contains("Te damos la bienvenida a Asocia", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Et donem la benvinguda a Asocia", html, StringComparison.Ordinal);
    }
}
