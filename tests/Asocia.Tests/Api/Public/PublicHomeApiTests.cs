using System.Net;
using Asocia.Core.Members;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Public;

// API publica de la portada: lectura anonima, texto en el idioma pedido con
// el otro como respaldo, datos de contacto y edicion solo del Admin.
public sealed class PublicHomeApiTests
{
    [Fact]
    public async Task Get_WithoutSession_ReturnsNameContactAndRequestedLanguage()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);

        await SavePublicHomeAsync(
            client,
            presentationEs: "Texto de presentación inventado.",
            presentationCa: "Text de presentació inventat.",
            phone: "600000000",
            address: "Carrer Inventat 1");

        var response = await fixture.Client.GetAsync("/api/v1/public/home?culture=ca");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Associació Inventada", body.RootElement.GetProperty("associationName").GetString());
        Assert.Equal("Text de presentació inventat.", body.RootElement.GetProperty("presentation").GetString());
        // El email y el telefono ya no viajan con la portada: solo se dice
        // si existen. Los datos se piden a mano con el boton (tarea 259).
        Assert.False(body.RootElement.TryGetProperty("contactEmail", out _));
        Assert.False(body.RootElement.TryGetProperty("phone", out _));
        Assert.True(body.RootElement.GetProperty("hasContactEmail").GetBoolean());
        Assert.True(body.RootElement.GetProperty("hasPhone").GetBoolean());
        Assert.Equal("Carrer Inventat 1", body.RootElement.GetProperty("address").GetString());
        Assert.False(body.RootElement.GetProperty("hasLogo").GetBoolean());
    }

    [Fact]
    public async Task Get_CatalanRequested_FallsBackToSpanish()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);

        await SavePublicHomeAsync(
            client,
            presentationEs: "Solo hay texto en castellano.",
            presentationCa: null);

        var response = await fixture.Client.GetAsync("/api/v1/public/home?culture=ca");

        using var body = await ReadJsonAsync(response);
        Assert.Equal("Solo hay texto en castellano.", body.RootElement.GetProperty("presentation").GetString());
    }

    [Fact]
    public async Task Get_SpanishRequested_FallsBackToCatalan()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);

        await SavePublicHomeAsync(
            client,
            presentationEs: null,
            presentationCa: "Només hi ha text en català.");

        var response = await fixture.Client.GetAsync("/api/v1/public/home?culture=es");

        using var body = await ReadJsonAsync(response);
        Assert.Equal("Només hi ha text en català.", body.RootElement.GetProperty("presentation").GetString());
    }

    [Fact]
    public async Task Get_WithoutPresentation_ReturnsNull()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);

        await SavePublicHomeAsync(client, presentationEs: null, presentationCa: null);

        var response = await fixture.Client.GetAsync("/api/v1/public/home");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            body.RootElement.GetProperty("presentation").ValueKind);
    }

    [Fact]
    public async Task Update_PublicHomeAsPresident_IsForbidden()
    {
        using var fixture = new ApiFixture();
        var president = await fixture.AddMemberAsync(role: AppRole.President);
        using var client = fixture.AuthenticatedClient(president.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            PublicHomeBody(presentationEs: "Cambio inventado"),
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_FromAssociationForm_KeepsPublicHomeContent()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);

        await SavePublicHomeAsync(
            client,
            presentationEs: "Texto que no se debe perder.",
            phone: "600111222",
            address: "Avinguda Inventada 2");

        // El formulario de Asociación no envía los campos de la portada:
        // null conserva lo que había.
        var csrf = await GetCsrfAsync(client);
        var update = await SendJsonAsync(
            client, HttpMethod.Put, "/api/v1/settings", ValidSettings(), csrf);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var response = await client.GetAsync("/api/v1/settings");
        using var body = await ReadJsonAsync(response);
        Assert.Equal(
            "Texto que no se debe perder.",
            body.RootElement.GetProperty("publicPresentationEs").GetString());
        Assert.Equal("600111222", body.RootElement.GetProperty("publicPhone").GetString());
        Assert.Equal(
            "Avinguda Inventada 2",
            body.RootElement.GetProperty("publicAddress").GetString());
    }

    [Fact]
    public async Task Update_TooLongPresentation_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        using var client = await AdminClientAsync(fixture);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            PublicHomeBody(presentationEs: new string('x', 4001)),
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("max_length", FirstError(problem, "publicPresentationEs"));
    }

    private static async Task<HttpClient> AdminClientAsync(ApiFixture fixture)
    {
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        return fixture.AuthenticatedClient(admin.Id);
    }

    private static async Task SavePublicHomeAsync(
        HttpClient client,
        string? presentationEs,
        string? presentationCa = null,
        string? phone = null,
        string? address = null)
    {
        var csrf = await GetCsrfAsync(client);
        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            PublicHomeBody(presentationEs, presentationCa, phone, address),
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static object PublicHomeBody(
        string? presentationEs = null,
        string? presentationCa = null,
        string? phone = null,
        string? address = null) =>
        new
        {
            name = "Associació Inventada",
            shortName = "Inventada",
            contactEmail = "contacte@example.org",
            defaultCulture = "es",
            timeZoneId = "Europe/Madrid",
            publicHomeEnabled = true,
            publicPresentationEs = presentationEs,
            publicPresentationCa = presentationCa,
            publicPhone = phone,
            publicAddress = address,
        };
}
