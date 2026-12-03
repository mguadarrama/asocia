using System.Net;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Members;

// Las cuentas tecnicas y los ids que no existen dan 404 con codigo estable,
// igual que en las paginas. Cubre los endpoints que no tienen otra prueba de
// error de dominio.
public sealed class MembersMissingMemberTests
{
    [Fact]
    public async Task ReadOfMissingMember_Returns404()
    {
        string[] urls =
        [
            "/api/v1/members/999999/history",
            "/api/v1/members/999999/leave-form",
            "/api/v1/members/999999/rejoin-form",
        ];
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        foreach (var url in urls)
        {
            var response = await client.GetAsync(url);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
        }
    }

    [Fact]
    public async Task ActionOnMissingMember_Returns404()
    {
        (HttpMethod Method, string Url, object? Body)[] requests =
        [
            (HttpMethod.Put, "/api/v1/members/999999", new
            {
                memberNumber = 999999,
                firstName = "Núria",
                lastName = "Pou Estel",
                email = "no-existe@example.org",
                joinedOn = "2027-01-15",
                sendInvitation = false,
            }),
            (HttpMethod.Post, "/api/v1/members/999999/leave", new
            {
                leftOn = "2027-03-31",
                leaveReason = "Voluntary",
            }),
            (HttpMethod.Post, "/api/v1/members/999999/rejoin", new { joinedOn = "2027-04-01" }),
            (HttpMethod.Post, "/api/v1/members/999999/invitations", new { }),
            (HttpMethod.Post, "/api/v1/members/999999/convert-to-system-account", new { }),
            (HttpMethod.Post, "/api/v1/members/999999/anonymize", new
            {
                confirmation = "1",
                atMemberRequest = true,
            }),
        ];
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        foreach (var (method, url, body) in requests)
        {
            var response = await MembersApi.SendJsonAsync(client, method, url, body, csrf);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
        }
    }
}
