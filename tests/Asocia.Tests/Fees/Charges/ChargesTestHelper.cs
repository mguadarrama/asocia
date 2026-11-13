using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

// Ayudas para los tests de deudas: tipos de cuota y envios de formularios.
// (PostFormAsync propio porque RecordPayment y Details exigen query en el
// GET del token, cosa que el helper de socios no permite.)
public static partial class ChargesTestHelper
{
    public static async Task<int> SeedFeeTypeAsync(
        IServiceProvider services,
        string name = "Cuota anual",
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Annual,
        decimal amount = 60)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(name: name, kind: kind, period: period, defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    public static async Task<string> GetStringAsync(HttpClient client, int memberId, string url)
    {
        using var request = Authed(HttpMethod.Get, url, memberId);
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await ReadHtmlAsync(response);
    }

    public static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        int memberId,
        string url,
        Dictionary<string, string?> fields,
        string? getUrl = null)
    {
        var html = await GetStringAsync(client, memberId, getUrl ?? url.Split('?')[0]);
        fields["__RequestVerificationToken"] = ExtractAntiforgeryToken(html);
        using var content = new FormUrlEncodedContent(fields!);
        using var post = Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        return await client.SendAsync(post);
    }

    public static HttpRequestMessage Authed(HttpMethod method, string url, int memberId)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    public static async Task<string> ReadHtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    public static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryRegex().Match(html);
        Assert.True(match.Success, "No se encontro el token antiforgery en el HTML.");
        return match.Groups["token"].Value;
    }

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="(?<token>[^"]+)" """)]
    private static partial Regex AntiforgeryRegex();
}
