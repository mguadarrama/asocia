using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Tests.Support;

namespace Asocia.Tests.Api.Settings;

// Ayudas locales de los tests de la API de ajustes. El token antiforgery se
// pide con el mismo cliente que hace la peticion: el token va ligado a la
// identidad, y con el esquema de test la identidad la fija la cabecera.
internal static class SettingsApiTestClient
{
    internal static async Task<string> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal static Task<HttpResponseMessage> SendJsonAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? csrfToken = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrfToken is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrfToken);
        }

        return client.SendAsync(request);
    }

    internal static Task<HttpResponseMessage> DeleteAsync(
        HttpClient client,
        string url,
        string? csrfToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, url);
        if (csrfToken is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrfToken);
        }

        return client.SendAsync(request);
    }

    internal static Task<HttpResponseMessage> UploadLogoAsync(
        HttpClient client,
        string? csrfToken,
        byte[] content,
        string fileName = "logo.png",
        string contentType = "image/png",
        string fieldName = "logo")
    {
        var multipart = new MultipartFormDataContent();
        var image = new ByteArrayContent(content);
        image.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        multipart.Add(image, fieldName, fileName);

        var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/logo")
        {
            Content = multipart,
        };
        if (csrfToken is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrfToken);
        }

        return client.SendAsync(request);
    }

    internal static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    internal static string? FirstError(JsonDocument problem, string field) =>
        problem.RootElement.GetProperty("errors").GetProperty(field)[0].GetString();

    // PNG de 1x1 inventado para los tests de subida.
    internal static readonly byte[] MinimalPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53, 0xDE,
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    internal static readonly byte[] FakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00];

    internal static object ValidSettings(
        string name = "Asocia",
        string? defaultCulture = "es",
        string? timeZoneId = "Europe/Madrid",
        int? anonymizeAfterYears = null) =>
        new
        {
            name,
            shortName = (string?)null,
            taxId = (string?)null,
            contactEmail = (string?)null,
            defaultCulture,
            timeZoneId,
            anonymizeAfterYears,
        };
}
