using System.Net;
using Asocia.Core.Members;
using Asocia.Tests.Support;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// Matriz de la tarea 243 en Ajustes: el Presidente consulta los ajustes, los
// roles y la privacidad (SettingsRead), pero no cambia nada ni ve la cola de
// emails. El Secretario y el Tesorero no entran en Configuración.
public sealed class SettingsPermissionsTests(SharedApiFixture shared)
    : IClassFixture<SharedApiFixture>
{
    public static TheoryData<string> SettingsReadEndpoints => new()
    {
        { "/api/v1/settings" },
        { "/api/v1/roles" },
        { "/api/v1/privacy" },
        { "/api/v1/privacy/candidate-count" },
    };

    [Theory]
    [MemberData(nameof(SettingsReadEndpoints))]
    public async Task President_CanReadSettings(string url)
    {
        var fixture = shared;
        var president = await fixture.AddMemberAsync(role: AppRole.President);
        using var client = fixture.AuthenticatedClient(president.Id);

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(SettingsReadEndpoints))]
    public async Task OtherRoles_CannotReadSettings(string url)
    {
        foreach (var role in new[] { AppRole.Secretary, AppRole.Treasurer })
        {
            var fixture = shared;
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);

            var response = await client.GetAsync(url);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            using var problem = await ApiFixture.ReadProblemAsync(response);
            Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task PresidentAndSecretaryAndTreasurer_CannotSeeEmailOutbox()
    {
        foreach (var role in new[]
                 {
                     AppRole.President, AppRole.Secretary, AppRole.Treasurer,
                 })
        {
            var fixture = shared;
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);

            var response = await client.GetAsync("/api/v1/email/outbox");

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    public static TheoryData<string, string> SettingsWriteEndpoints => new()
    {
        { "PUT", "/api/v1/settings" },
        { "PUT", "/api/v1/roles/1" },
        { "POST", "/api/v1/roles/system-accounts" },
        { "POST", "/api/v1/roles/system-accounts/1/activate" },
        { "POST", "/api/v1/roles/system-accounts/1/deactivate" },
        { "DELETE", "/api/v1/roles/system-accounts/1" },
        { "PUT", "/api/v1/privacy/notice" },
        { "POST", "/api/v1/privacy/candidates/1/anonymize" },
        { "POST", "/api/v1/privacy/anonymize-all" },
        { "POST", "/api/v1/email/outbox/retry" },
    };

    [Theory]
    [MemberData(nameof(SettingsWriteEndpoints))]
    public async Task PresidentSecretaryAndTreasurer_CannotWriteSettings(
        string method, string url)
    {
        foreach (var role in new[]
                 {
                     AppRole.President, AppRole.Secretary, AppRole.Treasurer,
                 })
        {
            var fixture = shared;
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);
            var csrf = await GetCsrfAsync(client);

            var response = await SendJsonAsync(
                client, new HttpMethod(method), url, body: new { }, csrf);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            using var problem = await ApiFixture.ReadProblemAsync(response);
            Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
        }
    }

    [Theory]
    [InlineData(AppRole.President)]
    [InlineData(AppRole.Secretary)]
    [InlineData(AppRole.Treasurer)]
    public async Task BoardRolesWithoutAdmin_CannotUploadLogo(AppRole role)
    {
        var fixture = shared;
        var member = await fixture.AddMemberAsync(role: role);
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await UploadLogoAsync(client, csrf, MinimalPng);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }
}
