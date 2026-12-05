using System.Net;
using Asocia.Core.Members;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// Estado del buzon de justificantes en Ajustes: solo el Admin lo lee. Sin
// Inbox:Imap:Host esta apagado y no se conecta a ningun servidor.
public sealed class InboxStatusApiTests
{
    [Fact]
    public async Task Get_AsAdminWithoutHost_ReturnsDisabled()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/settings/inbox");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.False(body.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal("Disabled", body.RootElement.GetProperty("state").GetString());
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            body.RootElement.GetProperty("lastReadAtUtc").ValueKind);
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            body.RootElement.GetProperty("lastErrorCode").ValueKind);
    }

    [Fact]
    public async Task Get_AsTreasurer_Returns403()
    {
        using var fixture = new ApiFixture();
        var treasurer = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await client.GetAsync("/api/v1/settings/inbox");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Get_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/settings/inbox");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
    }
}
