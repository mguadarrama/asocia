using System.Net;
using System.Text.RegularExpressions;
using Asocia.Tests.Support;

namespace Asocia.Tests.Auth;

// El login vacío no pasa la validación: el mensaje sale en castellano y,
// con la cultura ca, en catalán (incluido el data-val-* de cliente).
public sealed class LoginValidationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Login_EmptyEmail_ShowsSpanishMessage()
    {
        using var factory = new AsociaWebFactory(_data.Path) { UseRealAuthentication = true };
        var client = factory.CreateClient();

        var body = await PostLoginAsync(client, email: "", culture: null);

        Assert.Contains("es obligatorio", body, StringComparison.Ordinal);
        Assert.Contains("data-val-required", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_EmptyEmail_ShowsCatalanMessage_WithCaCulture()
    {
        using var factory = new AsociaWebFactory(_data.Path) { UseRealAuthentication = true };
        var client = factory.CreateClient();

        var body = await PostLoginAsync(client, email: "", culture: "ca");

        Assert.Contains("és obligatori", body, StringComparison.Ordinal);
    }

    private static async Task<string> PostLoginAsync(HttpClient client, string email, string? culture)
    {
        var get = new HttpRequestMessage(HttpMethod.Get, "/Auth/Login");
        if (culture is not null)
        {
            get.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        }

        var getResponse = await client.SendAsync(get);
        getResponse.EnsureSuccessStatusCode();
        var token = ExtractAntiforgeryToken(await getResponse.Content.ReadAsStringAsync());

        var post = new HttpRequestMessage(HttpMethod.Post, "/Auth/Login");
        if (culture is not null)
        {
            post.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        }

        post.Content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Email"] = email,
                ["__RequestVerificationToken"] = token,
            });
        var response = await client.SendAsync(post);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"(?<token>[^\"]+)\"");
        Assert.True(match.Success, "No se encontro el token antiforgery en el login.");
        return match.Groups["token"].Value;
    }
}
