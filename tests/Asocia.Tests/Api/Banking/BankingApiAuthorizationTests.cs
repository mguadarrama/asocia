using System.Net;

namespace Asocia.Tests.Api.Banking;

// Todos los endpoints de banco exigen la política Treasury, la misma que las
// páginas Razor de Pages/Banking. Ni el rol de socio ni la falta de sesión
// pueden usarlos.
public sealed class BankingApiAuthorizationTests
{
    public static TheoryData<string, string> TreasuryEndpoints => new()
    {
        { "GET", "/api/v1/bank-accounts" },
        { "GET", "/api/v1/bank-accounts/1" },
        { "PUT", "/api/v1/bank-accounts/1" },
        { "GET", "/api/v1/bank-statements" },
        { "POST", "/api/v1/bank-statements" },
        { "GET", "/api/v1/bank-movements" },
        { "GET", "/api/v1/reconciliation" },
        { "POST", "/api/v1/reconciliation/confirm-all" },
        { "GET", "/api/v1/reconciliation/1/done" },
        { "GET", "/api/v1/reconciliation/1/members" },
        { "POST", "/api/v1/reconciliation/1/confirm" },
        { "POST", "/api/v1/reconciliation/1/not-a-fee" },
        { "POST", "/api/v1/reconciliation/1/ignore" },
        { "POST", "/api/v1/reconciliation/1/undo" },
    };

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    public async Task WithoutSession_Returns401WithCode(string method, string url)
    {
        using var fixture = new ApiFixture();
        using var client = fixture.NewClient();

        var response = await BankingApiHelper.SendAsync(
            client, new HttpMethod(method), url, body: null, csrf: null);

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
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.SendAsync(
            client, new HttpMethod(method), url, body: null, csrf: csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Treasurer_IsAllowed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-accounts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
