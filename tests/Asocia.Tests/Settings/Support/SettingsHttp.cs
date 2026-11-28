using System.Net.Http;
using System.Text.RegularExpressions;
using Asocia.Tests.Support;

namespace Asocia.Tests.Settings.Support;

// Ayuda para enviar formularios de Razor Pages en los tests: descarga la
// página, extrae el token antiforgery y reenvía las cookies en el POST.
// Vive aquí (no en Support/) porque esa carpeta es un contrato compartido.
internal static partial class SettingsHttp
{
    [GeneratedRegex("__RequestVerificationToken[^>]*value=\"([^\"]+)\"", RegexOptions.Compiled)]
    private static partial Regex TokenPattern();

    public sealed record PageTokens(string Cookie, string Token);

    public static async Task<PageTokens> GetTokensAsync(HttpClient client, string url, int memberId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync();
        var match = TokenPattern().Match(html);
        Assert.True(match.Success, $"Sin token antiforgery en {url}.");

        var cookie = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? string.Join("; ", values.Select(v => v.Split(';')[0]))
            : "";
        return new PageTokens(cookie, match.Groups[1].Value);
    }

    public static async Task<string> ReadHtmlAsync(HttpResponseMessage response) =>
        System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    public static HttpRequestMessage Post(string url, int memberId, PageTokens tokens, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        if (!string.IsNullOrEmpty(tokens.Cookie))
        {
            request.Headers.Add("Cookie", tokens.Cookie);
        }

        request.Content = content;
        return request;
    }
}
