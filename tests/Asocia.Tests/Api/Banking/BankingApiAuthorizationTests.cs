using System.Net;
using Asocia.Core.Members;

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

    public static TheoryData<string, string> TreasuryWriteEndpoints => new()
    {
        { "PUT", "/api/v1/bank-accounts/1" },
        { "POST", "/api/v1/reconciliation/confirm-all" },
        { "POST", "/api/v1/reconciliation/1/confirm" },
        { "POST", "/api/v1/reconciliation/1/not-a-fee" },
        { "POST", "/api/v1/reconciliation/1/ignore" },
        { "POST", "/api/v1/reconciliation/1/undo" },
    };

    [Theory]
    [MemberData(nameof(TreasuryWriteEndpoints))]
    public async Task PresidentAndSecretary_CannotWriteBanking(string method, string url)
    {
        foreach (var role in new[] { AppRole.President, AppRole.Secretary })
        {
            using var fixture = new ApiFixture();
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);
            var csrf = await BankingApiHelper.GetCsrfAsync(client);

            var response = await BankingApiHelper.SendAsync(
                client, new HttpMethod(method), url, body: new { }, csrf: csrf);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            using var problem = await ApiFixture.ReadProblemAsync(response);
            Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
        }
    }

    [Theory]
    [InlineData(AppRole.President)]
    [InlineData(AppRole.Secretary)]
    public async Task PresidentAndSecretary_CannotImportStatements(AppRole role)
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: role);
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);
        using var file = new MemoryStream([1, 2, 3]);

        var response = await BankingApiHelper.PostMultipartAsync(
            client,
            "/api/v1/bank-statements",
            file,
            "extracto.xls",
            [],
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", problem.RootElement.GetProperty("code").GetString());
    }

    public static TheoryData<string> TreasuryReadEndpoints => new()
    {
        { "/api/v1/bank-accounts" },
        { "/api/v1/bank-accounts/1" },
        { "/api/v1/bank-statements" },
        { "/api/v1/bank-movements" },
        { "/api/v1/reconciliation" },
        { "/api/v1/reconciliation/1/done" },
        { "/api/v1/reconciliation/1/members" },
    };

    [Theory]
    [MemberData(nameof(TreasuryReadEndpoints))]
    public async Task SecretaryAndPresident_CanReadBanking(string url)
    {
        foreach (var role in new[] { AppRole.Secretary, AppRole.President })
        {
            using var fixture = new ApiFixture();
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);

            var response = await BankingApiHelper.GetAsync(client, url);

            Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
