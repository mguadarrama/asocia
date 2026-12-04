using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// API de Ajustes → Asociación: lectura, guardado y logo. Los permisos son
// los de la página: solo el administrador, salvo el logo, que es público.
public sealed class SettingsApiTests
{
    [Fact]
    public async Task Get_AsAdmin_ReturnsSettingsAndTimeZones()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Asocia", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("es", body.RootElement.GetProperty("defaultCulture").GetString());
        Assert.Equal("Europe/Madrid", body.RootElement.GetProperty("timeZoneId").GetString());
        Assert.False(body.RootElement.GetProperty("hasLogo").GetBoolean());
        var zones = body.RootElement.GetProperty("timeZones");
        Assert.True(zones.GetArrayLength() > 0);
        Assert.Equal("Europe/Madrid", zones[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Get_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/settings");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Get_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_AsAdmin_SavesSettings()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            new
            {
                name = "Asociación Inventada",
                shortName = "Inventada",
                taxId = "B00000000",
                contactEmail = "contacto@example.org",
                defaultCulture = "ca",
                timeZoneId = "Europe/Madrid",
                anonymizeAfterYears = 3,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var get = await client.GetAsync("/api/v1/settings");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var body = await ReadJsonAsync(get);
        Assert.Equal("Asociación Inventada", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("ca", body.RootElement.GetProperty("defaultCulture").GetString());
        Assert.Equal(3, body.RootElement.GetProperty("anonymizeAfterYears").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.AssociationSettings.FindAsync(1);
        Assert.NotNull(stored);
        Assert.Equal("contacto@example.org", stored!.ContactEmail);
    }

    [Fact]
    public async Task Update_EmptyName_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client, HttpMethod.Put, "/api/v1/settings", ValidSettings(name: "  "), csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("required", FirstError(problem, "name"));
    }

    [Fact]
    public async Task Update_InvalidContactEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            new
            {
                name = "Asocia",
                shortName = (string?)null,
                taxId = (string?)null,
                contactEmail = "no-es-un-email",
                defaultCulture = "es",
                timeZoneId = "Europe/Madrid",
                anonymizeAfterYears = (int?)null,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("email", FirstError(problem, "contactEmail"));
    }

    [Fact]
    public async Task Update_UnknownTimeZone_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            ValidSettings(timeZoneId: "Marte/Olympus"),
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("time_zone", FirstError(problem, "timeZoneId"));
    }

    [Fact]
    public async Task Update_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client, HttpMethod.Put, "/api/v1/settings", ValidSettings(), csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Update_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client, HttpMethod.Put, "/api/v1/settings", ValidSettings(), csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UploadLogo_Png_IsServedAnonymouslyWithCache()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var upload = await UploadLogoAsync(client, csrf, MinimalPng);
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);

        var logo = await fixture.Client.GetAsync("/api/v1/settings/logo");
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(MinimalPng, await logo.Content.ReadAsByteArrayAsync());
        Assert.Contains("max-age=86400", logo.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);
        Assert.True(logo.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", string.Join(" ", nosniff), StringComparison.Ordinal);

        var etag = logo.Headers.ETag;
        Assert.NotNull(etag);
        var notModified = new HttpRequestMessage(HttpMethod.Get, "/api/v1/settings/logo");
        notModified.Headers.IfNoneMatch.Add(etag!);
        var cached = await fixture.Client.SendAsync(notModified);
        Assert.Equal(HttpStatusCode.NotModified, cached.StatusCode);
    }

    [Fact]
    public async Task UploadLogo_Svg_IsServedWithSandboxAndNosniff()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);
        var svg = System.Text.Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\" "
            + "width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>");

        var upload = await UploadLogoAsync(
            client, csrf, svg, "logo.svg", AssociationLogo.SvgContentType);
        Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);

        var logo = await fixture.Client.GetAsync("/api/v1/settings/logo");

        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/svg+xml", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(svg, await logo.Content.ReadAsByteArrayAsync());
        Assert.True(logo.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", string.Join(" ", nosniff), StringComparison.Ordinal);
        Assert.True(
            logo.Headers.TryGetValues("Content-Security-Policy", out var csp),
            "El SVG se sirve sin Content-Security-Policy.");
        Assert.Contains("sandbox", string.Join(" ", csp), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadLogo_ExeRenamedToPng_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await UploadLogoAsync(client, csrf, FakeExe);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("invalid_type", FirstError(problem, "logo"));
    }

    [Fact]
    public async Task UploadLogo_TooBig_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);
        var big = new byte[AssociationLogo.MaxBytes + 1];
        Array.Copy(MinimalPng, big, MinimalPng.Length);

        var response = await UploadLogoAsync(client, csrf, big);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("max_size", FirstError(problem, "logo"));
    }

    [Fact]
    public async Task UploadLogo_RequestOverTwoMiB_Returns413()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        // El PNG es pequeño y válido; lo que pasa de 2 MiB es otra parte.
        var form = new MultipartFormDataContent();
        var image = new ByteArrayContent(MinimalPng);
        image.Headers.ContentType =
            new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(image, "logo", "logo.png");
        form.Add(new StringContent(new string('x', 3 * 1024 * 1024)), "padding");
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/logo")
        {
            Content = form,
        };
        request.Headers.Add("X-XSRF-TOKEN", csrf);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("request.too_large", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task UploadLogo_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await UploadLogoAsync(fixture.Client, csrf, MinimalPng);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UploadLogo_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await UploadLogoAsync(client, csrf, MinimalPng);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetLogo_WithoutLogo_Returns404()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/settings/logo");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // El tipo de entidad (asociacion o cooperativa) decide que modulos se
    // activan. Por defecto, asociacion; solo el Admin lo cambia.
    [Fact]
    public async Task Update_EntityKind_IsAdminOnlyAndPersists()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(
            email: "admin1@example.org", role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var initial = await client.GetAsync("/api/v1/settings");
        using (var before = await ReadJsonAsync(initial))
        {
            Assert.Equal("Association", before.RootElement.GetProperty("entityKind").GetString());
        }

        var update = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            new
            {
                name = "Cooperativa Inventada",
                defaultCulture = "es",
                timeZoneId = "Europe/Madrid",
                entityKind = "Cooperative",
            },
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        var get = await client.GetAsync("/api/v1/settings");
        using (var body = await ReadJsonAsync(get))
        {
            Assert.Equal("Cooperative", body.RootElement.GetProperty("entityKind").GetString());
        }

        // Un tipo que no existe no se guarda.
        var invalid = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            new
            {
                name = "Cooperativa Inventada",
                defaultCulture = "es",
                timeZoneId = "Europe/Madrid",
                entityKind = "Fundacion",
            },
            csrf);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var treasurer = await fixture.AddMemberAsync(
            email: "tesorero1@example.org", role: AppRole.Treasurer);
        using var treasurerClient = fixture.AuthenticatedClient(treasurer.Id);
        var forbidden = await SendJsonAsync(
            treasurerClient,
            HttpMethod.Put,
            "/api/v1/settings",
            new { name = "Otra", entityKind = "Association" },
            null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
