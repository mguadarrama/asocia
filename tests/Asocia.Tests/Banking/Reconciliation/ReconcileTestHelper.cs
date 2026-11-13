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
        List<KeyValuePair<string, string?>> fields)
    {
        var html = await MembersTestHelper.GetStringAsync(client, memberId, url.Split('?')[0]);
        var token = MembersTestHelper.ExtractAntiforgeryToken(html);
        var body = new List<KeyValuePair<string, string?>>(fields)
        {
            new("__RequestVerificationToken", token),
        };

        using var content = new FormUrlEncodedContent(body!);
        var post = MembersTestHelper.Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        post.Headers.Add("HX-Request", "true");
        return await client.SendAsync(post);
    }
}
