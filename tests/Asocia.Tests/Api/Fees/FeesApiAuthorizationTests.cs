using System.Net;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Fees;

// Todos los endpoints de cuotas de gestion exigen la politica Treasury, la
// misma que las paginas Razor. /me/fees es la excepcion: lo puede usar
// cualquier socio (politica Member), asi que no tiene caso de 403.
public sealed class FeesApiAuthorizationTests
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
        { "POST", "/api/v1/fee-charges/1/cancel" },
        { "GET", "/api/v1/fee-charges/1/payment-form" },
        { "POST", "/api/v1/fee-charges/1/payments" },
        { "DELETE", "/api/v1/fee-charges/1/payments/1" },
        { "POST", "/api/v1/fee-charges/1/payments/1/undo-reconciliation" },
    };

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    [InlineData("GET", "/api/v1/me/fees")]
    public async Task WithoutSession_Returns401WithCode(string method, string url)
    {
        using var fixture = new ApiFixture();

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
        using var fixture = new ApiFixture();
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
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
