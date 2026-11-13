using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Ayudas para los tests del modulo de socios: crear usuarios con roles,
// enviar formularios Razor (con antiforgery) y localizar los fixtures.
public static partial class MembersTestHelper
{
    public static async Task<int> SeedMemberAsync(
        IServiceProvider services,
        string? email = null,
        int? number = null,
        string firstName = "Marta",
        string lastName = "Puig Soler",
        DateOnly? joinedOn = null,
        DateOnly? birthDate = null,
        DateOnly? leftOn = null,
        LeaveReason? leaveReason = null,
        TimeProvider? time = null,
        params AppRole[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: email, joinedOn: joinedOn, time: time);
        member.FirstName = firstName;
        member.LastName = lastName;
        if (number.HasValue)
        {
            member.MemberNumber = number.Value;
        }

        if (birthDate.HasValue)
        {
            member.BirthDate = birthDate.Value;
        }

        if (leftOn.HasValue)
        {
            member.LeftOn = leftOn.Value;
            member.LeaveReason = leaveReason ?? LeaveReason.Voluntary;
        }

        db.Members.Add(member);
        await db.SaveChangesAsync();

        foreach (var role in roles)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        if (roles.Length > 0)
        {
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    public static HttpRequestMessage Authed(HttpMethod method, string url, int memberId)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    public static async Task<string> GetStringAsync(HttpClient client, int memberId, string url)
    {
        var response = await client.SendAsync(Authed(HttpMethod.Get, url, memberId));
        response.EnsureSuccessStatusCode();
        return await ReadHtmlAsync(response);
    }

    // Razor codifica los acentos como entidades HTML (&#xFA;); al
    // decodificar, los tests leen el texto tal como lo ve el usuario.
    public static async Task<string> ReadHtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    public static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryRegex().Match(html);
        Assert.True(match.Success, "No se encontro el token antiforgery en el HTML.");
        return match.Groups["token"].Value;
    }

    // GET para la cookie + token y POST del formulario en el mismo cliente.
    public static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        int memberId,
        string url,
        Dictionary<string, string?> fields)
    {
        var html = await GetStringAsync(client, memberId, url.Split('?')[0]);
        var token = ExtractAntiforgeryToken(html);
        fields["__RequestVerificationToken"] = token;
        using var content = new FormUrlEncodedContent(fields!);
        var post = Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        return await client.SendAsync(post);
    }

    public static async Task<HttpResponseMessage> PostMultipartAsync(
        HttpClient client,
        int memberId,
        string url,
        string fileName,
        byte[] fileBytes,
        Dictionary<string, string>? extraFields = null)
    {
        var html = await GetStringAsync(client, memberId, url.Split('?')[0]);
        var token = ExtractAntiforgeryToken(html);

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        if (extraFields is not null)
        {
            foreach (var (key, value) in extraFields)
            {
                content.Add(new StringContent(value), key);
            }
        }

        var file = new ByteArrayContent(fileBytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        content.Add(file, "Upload", fileName);

        var post = Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        return await client.SendAsync(post);
    }

    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, int memberId) =>
        await client.SendAsync(Authed(method, url, memberId));

    public static byte[] FixtureBytes(string name) => File.ReadAllBytes(FixturePath(name));

    public static string FixturePath(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir, "tests", "Asocia.Tests", "Fixtures", "Members", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException($"No se encontro el fixture {name}.");
    }

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="(?<token>[^"]+)" """)]
    private static partial Regex AntiforgeryRegex();
}
