using System.Net;
using System.Text.Json;
using Asocia.Core.Members;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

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

    // El texto guardado por la asociacion se devuelve tal cual: la API no
    // escapa ni filtra el contenido; es React quien lo pinta como texto.
    [Fact]
    public async Task PrivacyNotice_CustomText_ReturnsItVerbatim()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);
        var notice = "<script>alert('inventado')</script>\n\nTexto con <b>negrita</b>.";

        var save = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/privacy/notice",
            new { privacyNotice = notice },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);

        var response = await fixture.Client.GetAsync("/api/v1/privacy-notice");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paragraphs = body.RootElement.GetProperty("paragraphs").EnumerateArray()
            .Select(paragraph => paragraph.GetString())
            .ToList();
        Assert.Equal(
            ["<script>alert('inventado')</script>", "Texto con <b>negrita</b>."],
            paragraphs);
    }
}
