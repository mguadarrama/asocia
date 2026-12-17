using System.Net;
using Asocia.Core.Members;
using Asocia.Tests.Support;

namespace Asocia.Tests.Api.Fees;

// Todos los endpoints de cuotas de gestion exigen la politica Treasury, la
// misma que las paginas Razor. /me/fees es la excepcion: lo puede usar
// cualquier socio (politica Member), asi que no tiene caso de 403.
public sealed class FeesApiAuthorizationTests(SharedApiFixture shared)
    : IClassFixture<SharedApiFixture>
{
    public static TheoryData<string, string> TreasuryEndpoints => new()
    {
        { "GET", "/api/v1/fee-types" },
        { "GET", "/api/v1/fee-types/1" },
        { "POST", "/api/v1/fee-types" },
        { "PUT", "/api/v1/fee-types/1" },
        { "POST", "/api/v1/fee-types/1/toggle-active" },
        { "DELETE", "/api/v1/fee-types/1" },
        { "POST", "/api/v1/fee-types/1/assign-to-active-members" },
        { "GET", "/api/v1/fee-charges" },
        { "GET", "/api/v1/fee-charges/export" },
        { "GET", "/api/v1/fee-charges/create-form" },
        { "GET", "/api/v1/fee-charges/generate-form" },
        { "GET", "/api/v1/fee-charges/by-member/1" },
        { "GET", "/api/v1/fee-charges/1" },
        { "POST", "/api/v1/fee-charges" },
        { "POST", "/api/v1/fee-charges/generate" },
        { "POST", "/api/v1/fee-charges/ensure-due" },
        { "POST", "/api/v1/fee-charges/emit-pending-receipts" },
        { "GET", "/api/v1/receipts/1" },
        { "POST", "/api/v1/receipts/1/cancel" },
        { "POST", "/api/v1/fee-charges/1/cancel" },
        { "GET", "/api/v1/fee-charges/1/payment-form" },
        { "POST", "/api/v1/fee-charges/1/payments" },
        { "DELETE", "/api/v1/fee-charges/1/payments/1" },
        { "POST", "/api/v1/fee-charges/1/payments/1/undo-reconciliation" },
    };

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    [InlineData("GET", "/api/v1/me/fees")]
    [InlineData("GET", "/api/v1/receipts/1/pdf")]
    public async Task WithoutSession_Returns401WithCode(string method, string url)
    {
        var fixture = shared;

        var response = await FeesApiHelper.SendAsync(
            fixture.Client, new HttpMethod(method), url, body: null, csrf: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.required", problem.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    public async Task MemberWithoutTreasuryRole_Returns403WithCode(string method, string url)
    {
        var fixture = shared;
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.SendAsync(
            client, new HttpMethod(method), url, body: new { }, csrf: csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task MeFees_WithAnyMember_IsAllowed()
    {
        var fixture = shared;
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Todo lo que cambia datos sigue siendo solo del Tesorero y del Admin:
    // el Presidente y el Secretario consultan, no operan.
    public static TheoryData<string, string> TreasuryWriteEndpoints => new()
    {
        { "POST", "/api/v1/fee-types" },
        { "PUT", "/api/v1/fee-types/1" },
        { "POST", "/api/v1/fee-types/1/toggle-active" },
        { "DELETE", "/api/v1/fee-types/1" },
        { "POST", "/api/v1/fee-types/1/assign-to-active-members" },
        { "POST", "/api/v1/fee-charges" },
        { "POST", "/api/v1/fee-charges/generate" },
        { "POST", "/api/v1/fee-charges/ensure-due" },
        { "POST", "/api/v1/fee-charges/emit-pending-receipts" },
        { "POST", "/api/v1/receipts/1/cancel" },
        { "POST", "/api/v1/fee-charges/1/cancel" },
        { "POST", "/api/v1/fee-charges/1/payments" },
        { "DELETE", "/api/v1/fee-charges/1/payments/1" },
        { "POST", "/api/v1/fee-charges/1/payments/1/undo-reconciliation" },
    };

    [Theory]
    [MemberData(nameof(TreasuryWriteEndpoints))]
    public async Task PresidentAndSecretary_CannotWriteTreasury(string method, string url)
    {
        foreach (var role in new[] { AppRole.President, AppRole.Secretary })
        {
            var fixture = shared;
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);
            var csrf = await FeesApiHelper.GetCsrfAsync(client);

            var response = await FeesApiHelper.SendAsync(
                client, new HttpMethod(method), url, body: new { }, csrf: csrf);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("auth.forbidden", await ReadCodeAsync(response));
        }
    }

    // Todas las lecturas de tesorería las ven también el Secretario y el
    // Presidente (política TreasuryRead).
    public static TheoryData<string> TreasuryReadEndpoints => new()
    {
        { "/api/v1/fee-types" },
        { "/api/v1/fee-types/1" },
        { "/api/v1/fee-charges" },
        { "/api/v1/fee-charges/export" },
        { "/api/v1/fee-charges/create-form" },
        { "/api/v1/fee-charges/generate-form" },
        { "/api/v1/fee-charges/by-member/1" },
        { "/api/v1/fee-charges/1" },
        { "/api/v1/fee-charges/1/payment-form" },
        { "/api/v1/receipts/1" },
    };

    [Theory]
    [MemberData(nameof(TreasuryReadEndpoints))]
    public async Task SecretaryAndPresident_CanReadFees(string url)
    {
        foreach (var role in new[] { AppRole.Secretary, AppRole.President })
        {
            var fixture = shared;
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);

            var response = await FeesApiHelper.GetAsync(client, url);

            // Los ids inventados pueden no existir (404), pero nunca 403.
            Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = await ApiFixture.ReadProblemAsync(response);
        return problem.RootElement.GetProperty("code").GetString();
    }
}
