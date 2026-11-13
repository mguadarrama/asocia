using Asocia.Tests.Members;
using Asocia.Tests.Support;

namespace Asocia.Tests.Banking.Reconciliation;

// POST de formularios de la página de conciliación con cabecera HX-Request
// (simula htmx). Propio de esta carpeta: tests/*/Support no se toca.
public static class ReconcileTestHelper
{
    public static async Task<HttpResponseMessage> PostHtmxFormAsync(
        HttpClient client,
        int memberId,
        string url,
        List<KeyValuePair<string, string?>> fields,
        string? culture = null)
    {
        var get = MembersTestHelper.Authed(HttpMethod.Get, url.Split('?')[0], memberId);
        if (culture is not null)
        {
            get.Headers.Add("Cookie", $".AspNetCore.Culture=c={culture}|uic={culture}");
        }

        var html = await MembersTestHelper.ReadHtmlAsync(await client.SendAsync(get));
        var token = MembersTestHelper.ExtractAntiforgeryToken(html);
        var body = new List<KeyValuePair<string, string?>>(fields)
        {
            new("__RequestVerificationToken", token),
        };

        using var content = new FormUrlEncodedContent(body!);
        var post = MembersTestHelper.Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        post.Headers.Add("HX-Request", "true");
        if (culture is not null)
        {
            post.Headers.Add("Cookie", $".AspNetCore.Culture=c={culture}|uic={culture}");
        }

        return await client.SendAsync(post);
    }
}
