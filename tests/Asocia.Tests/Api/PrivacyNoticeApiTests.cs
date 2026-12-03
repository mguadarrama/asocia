using System.Net;
using System.Text.Json;

namespace Asocia.Tests.Api;

// El aviso de privacidad publico no necesita sesion y el texto por defecto
// sale en el idioma de la query (o en el de la asociacion si no se indica).
public sealed class PrivacyNoticeApiTests
{
    [Fact]
    public async Task PrivacyNotice_IsAnonymous_AndReturnsDefaultText()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/privacy-notice");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Asocia", body.RootElement.GetProperty("associationName").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("contactEmail").ValueKind);
        var paragraphs = body.RootElement.GetProperty("paragraphs").EnumerateArray().ToList();
        Assert.NotEmpty(paragraphs);
        Assert.Contains(paragraphs, p => p.GetString()!.Contains("Responsable del tratamiento", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PrivacyNotice_WithCatalanCulture_ReturnsCatalanText()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/privacy-notice?culture=ca");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paragraphs = body.RootElement.GetProperty("paragraphs").EnumerateArray().ToList();
        Assert.Contains(paragraphs, p => p.GetString()!.Contains("Responsable del tractament", StringComparison.Ordinal));
    }
}
