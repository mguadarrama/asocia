using System.Net;
using Asocia.Core.Members;
using Asocia.Tests.Support;

namespace Asocia.Tests.Api.Members;

// /api nunca redirige: cada endpoint de socios responde 401 sin sesion y 403
// con una sesion que no tiene el permiso que pide la pagina equivalente.
public sealed class MembersAuthorizationTests(SharedApiFixture shared)
    : IClassFixture<SharedApiFixture>
{
    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "/api/v1/members" },
        { "GET", "/api/v1/members/export" },
        { "GET", "/api/v1/members/import-sample" },
        { "GET", "/api/v1/members/new" },
        { "GET", "/api/v1/members/123" },
        { "GET", "/api/v1/members/123/history" },
        { "GET", "/api/v1/members/123/edit-form" },
        { "GET", "/api/v1/members/123/leave-form" },
        { "GET", "/api/v1/members/123/rejoin-form" },
        { "POST", "/api/v1/members" },
        { "POST", "/api/v1/members/123/leave" },
        { "POST", "/api/v1/members/123/rejoin" },
        { "POST", "/api/v1/members/123/invitations" },
        { "POST", "/api/v1/members/invitations" },
        { "POST", "/api/v1/members/123/convert-to-system-account" },
        { "POST", "/api/v1/members/123/anonymize" },
        { "POST", "/api/v1/members/imports/preview" },
        { "POST", "/api/v1/members/imports/token/commit" },
        { "PUT", "/api/v1/members/123" },
        { "PUT", "/api/v1/members/123/leave" },
        { "PUT", "/api/v1/members/123/email" },
    };

    // Rol que si entra en la API pero no tiene el permiso del endpoint:
    // socio sin cargo para lo de la Junta, tesorero y presidente para lo de
    // secretaria, secretaria/tesorero/presidente para lo de administracion.
    public static TheoryData<string, string, AppRole?> Forbidden => new()
    {
        { "GET", "/api/v1/members", null },
        { "GET", "/api/v1/members/123", null },
        { "GET", "/api/v1/members/123/history", null },
        // Un socio sin cargo tampoco entra en nada de la gestion del
        // registro: ni las altas y bajas, ni la exportacion, ni la
        // importacion, ni los formularios que las preparan.
        { "GET", "/api/v1/members/new", null },
        { "GET", "/api/v1/members/123/edit-form", null },
        { "GET", "/api/v1/members/123/leave-form", null },
        { "GET", "/api/v1/members/123/rejoin-form", null },
        { "GET", "/api/v1/members/export", null },
        { "GET", "/api/v1/members/import-sample", null },
        { "POST", "/api/v1/members", null },
        { "POST", "/api/v1/members/123/leave", null },
        { "POST", "/api/v1/members/123/rejoin", null },
        { "POST", "/api/v1/members/123/invitations", null },
        { "POST", "/api/v1/members/invitations", null },
        { "POST", "/api/v1/members/123/convert-to-system-account", null },
        { "POST", "/api/v1/members/imports/preview", null },
        { "POST", "/api/v1/members/imports/token/commit", null },
        { "PUT", "/api/v1/members/123", null },
        { "PUT", "/api/v1/members/123/leave", null },
        { "GET", "/api/v1/members/export", AppRole.Treasurer },
        { "GET", "/api/v1/members/export", AppRole.President },
        { "GET", "/api/v1/members/import-sample", AppRole.Secretary },
        { "GET", "/api/v1/members/import-sample", AppRole.Treasurer },
        { "GET", "/api/v1/members/import-sample", AppRole.President },
        { "GET", "/api/v1/members/new", AppRole.Treasurer },
        { "GET", "/api/v1/members/new", AppRole.President },
        { "GET", "/api/v1/members/123/edit-form", AppRole.Treasurer },
        { "GET", "/api/v1/members/123/edit-form", AppRole.President },
        { "GET", "/api/v1/members/123/leave-form", AppRole.Treasurer },
        { "GET", "/api/v1/members/123/leave-form", AppRole.President },
        { "GET", "/api/v1/members/123/rejoin-form", AppRole.Treasurer },
        { "GET", "/api/v1/members/123/rejoin-form", AppRole.President },
        { "POST", "/api/v1/members", AppRole.Treasurer },
        { "POST", "/api/v1/members", AppRole.President },
        { "POST", "/api/v1/members/123/leave", AppRole.Treasurer },
        { "POST", "/api/v1/members/123/leave", AppRole.President },
        { "POST", "/api/v1/members/123/rejoin", AppRole.Treasurer },
        { "POST", "/api/v1/members/123/rejoin", AppRole.President },
        { "POST", "/api/v1/members/123/invitations", AppRole.Treasurer },
        { "POST", "/api/v1/members/123/invitations", AppRole.President },
        { "POST", "/api/v1/members/invitations", AppRole.Treasurer },
        { "POST", "/api/v1/members/invitations", AppRole.President },
        { "POST", "/api/v1/members/imports/preview", AppRole.Secretary },
        { "POST", "/api/v1/members/imports/preview", AppRole.Treasurer },
        { "POST", "/api/v1/members/imports/preview", AppRole.President },
        { "POST", "/api/v1/members/imports/token/commit", AppRole.Secretary },
        { "POST", "/api/v1/members/imports/token/commit", AppRole.Treasurer },
        { "POST", "/api/v1/members/imports/token/commit", AppRole.President },
        { "PUT", "/api/v1/members/123", AppRole.Treasurer },
        { "PUT", "/api/v1/members/123", AppRole.President },
        { "PUT", "/api/v1/members/123/leave", AppRole.Treasurer },
        { "PUT", "/api/v1/members/123/leave", AppRole.President },
        { "PUT", "/api/v1/members/123/email", null },
        { "POST", "/api/v1/members/123/convert-to-system-account", AppRole.Secretary },
        { "POST", "/api/v1/members/123/convert-to-system-account", AppRole.Treasurer },
        { "POST", "/api/v1/members/123/convert-to-system-account", AppRole.President },
        { "POST", "/api/v1/members/123/anonymize", null },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Endpoint_WithoutSession_Returns401(string method, string url)
    {
        var fixture = shared;

        var response = await MembersApi.SendJsonAsync(
            fixture.Client, new HttpMethod(method), url, null, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.required", await MembersApi.ReadCodeAsync(response));
    }

    [Theory]
    [MemberData(nameof(Forbidden))]
    public async Task Endpoint_WithoutPermission_Returns403(
        string method, string url, AppRole? role)
    {
        var fixture = shared;
        var member = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await MembersApi.SendJsonAsync(
            client, new HttpMethod(method), url, null, null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.forbidden", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task BoardEndpoints_AreOpenToTreasurer()
    {
        var fixture = shared;
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var list = await client.GetAsync("/api/v1/members");
        var details = await client.GetAsync($"/api/v1/members/{treasurer.Id}");

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
    }

    [Theory]
    [InlineData(AppRole.Secretary)]
    [InlineData(AppRole.President)]
    [InlineData(AppRole.Admin)]
    public async Task BoardEndpoints_AreOpenToEveryBoardRole(AppRole role)
    {
        var fixture = shared;
        var member = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(member.Id);

        var list = await client.GetAsync("/api/v1/members");
        var details = await client.GetAsync($"/api/v1/members/{member.Id}");
        var history = await client.GetAsync($"/api/v1/members/{member.Id}/history");

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
    }
}
