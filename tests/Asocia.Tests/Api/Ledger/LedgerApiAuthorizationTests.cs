using System.Net;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Ledger;

// Todos los endpoints de Caja exigen la política Treasury, la misma que las
// páginas Razor de Pages/Ledger; el Estado de cuentas exige Board, como su
// página. Ni el rol de socio ni la falta de sesión pueden usarlos.
public sealed class LedgerApiAuthorizationTests
{
    public static TheoryData<string, string> TreasuryEndpoints => new()
    {
        { "GET", "/api/v1/cash-accounts" },
        { "GET", "/api/v1/cash-accounts/1" },
        { "POST", "/api/v1/cash-accounts" },
        { "PUT", "/api/v1/cash-accounts/1" },
        { "POST", "/api/v1/cash-accounts/1/toggle-active" },
        { "GET", "/api/v1/cash-entries" },
        { "GET", "/api/v1/cash-entries/fee-members" },
        { "POST", "/api/v1/cash-entries/fee-payments" },
        { "GET", "/api/v1/cash-entries/1" },
        { "POST", "/api/v1/cash-entries" },
        { "PUT", "/api/v1/cash-entries/1" },
        { "DELETE", "/api/v1/cash-entries/1" },
        { "GET", "/api/v1/ledger-categories" },
        { "GET", "/api/v1/ledger-categories/next-sort-order" },
        { "GET", "/api/v1/ledger-categories/1" },
        { "POST", "/api/v1/ledger-categories" },
        { "PUT", "/api/v1/ledger-categories/1" },
        { "POST", "/api/v1/ledger-categories/1/toggle-active" },
        { "GET", "/api/v1/category-rules" },
        { "PUT", "/api/v1/category-rules/1/category" },
        { "DELETE", "/api/v1/category-rules/1" },
        { "GET", "/api/v1/ledger-movements" },
        { "GET", "/api/v1/ledger-movements/pending" },
        { "POST", "/api/v1/ledger-movements/classify-suggestions" },
        { "POST", "/api/v1/ledger-movements/1/classify" },
        { "POST", "/api/v1/ledger-movements/1/unclassify" },
        { "PUT", "/api/v1/ledger-movements/1/category" },
        { "DELETE", "/api/v1/ledger-movements/1/category" },
        { "GET", "/api/v1/account-statement" },
        { "GET", "/api/v1/ledger/export?from=2027-01-01&to=2027-03-31" },
        { "GET", "/api/v1/ledger/export/summary?from=2027-01-01&to=2027-03-31" },
    };

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    public async Task WithoutSession_Returns401WithCode(string method, string url)
    {
        using var fixture = new ApiFixture();
        using var client = fixture.NewClient();

        var response = await LedgerApiHelper.SendAsync(
            client, new HttpMethod(method), url, body: null, csrf: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.required", LedgerApiHelper.Code(problem));
    }

    [Theory]
    [MemberData(nameof(TreasuryEndpoints))]
    public async Task MemberWithoutTreasuryRole_Returns403WithCode(string method, string url)
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await LedgerApiHelper.SendAsync(
            client, new HttpMethod(method), url, body: null, csrf: csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("auth.forbidden", LedgerApiHelper.Code(problem));
    }

    // El secretario ve el Estado de cuentas (política Board) pero no puede
    // tocar la caja (Treasury).
    [Fact]
    public async Task Secretary_CanReadAccountStatement()
    {
        using var fixture = new ApiFixture();
        var secretary = await LedgerApiHelper.AddSecretaryAsync(fixture);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await LedgerApiHelper.GetAsync(
            client, "/api/v1/account-statement?range=year");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Secretary_CanReadCashButNotWriteIt()
    {
        using var fixture = new ApiFixture();
        var secretary = await LedgerApiHelper.AddSecretaryAsync(fixture);
        using var client = fixture.AuthenticatedClient(secretary.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var read = await LedgerApiHelper.GetAsync(client, "/api/v1/cash-entries");
        var write = await LedgerApiHelper.PutAsync(
            client, "/api/v1/cash-entries/1", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    public static TheoryData<string, string> TreasuryWriteEndpoints => new()
    {
        { "POST", "/api/v1/cash-accounts" },
        { "PUT", "/api/v1/cash-accounts/1" },
        { "POST", "/api/v1/cash-accounts/1/toggle-active" },
        { "POST", "/api/v1/cash-entries/fee-payments" },
        { "POST", "/api/v1/cash-entries" },
        { "PUT", "/api/v1/cash-entries/1" },
        { "DELETE", "/api/v1/cash-entries/1" },
        { "POST", "/api/v1/ledger-categories" },
        { "PUT", "/api/v1/ledger-categories/1" },
        { "POST", "/api/v1/ledger-categories/1/toggle-active" },
        { "PUT", "/api/v1/category-rules/1/category" },
        { "DELETE", "/api/v1/category-rules/1" },
        { "POST", "/api/v1/ledger-movements/classify-suggestions" },
        { "POST", "/api/v1/ledger-movements/1/classify" },
        { "POST", "/api/v1/ledger-movements/1/unclassify" },
        { "PUT", "/api/v1/ledger-movements/1/category" },
        { "DELETE", "/api/v1/ledger-movements/1/category" },
    };

    [Theory]
    [MemberData(nameof(TreasuryWriteEndpoints))]
    public async Task PresidentAndSecretary_CannotWriteLedger(string method, string url)
    {
        foreach (var role in new[] { AppRole.President, AppRole.Secretary })
        {
            using var fixture = new ApiFixture();
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);
            var csrf = await LedgerApiHelper.GetCsrfAsync(client);

            var response = await LedgerApiHelper.SendAsync(
                client, new HttpMethod(method), url, body: new { }, csrf: csrf);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            using var problem = await ApiFixture.ReadProblemAsync(response);
            Assert.Equal("auth.forbidden", LedgerApiHelper.Code(problem));
        }
    }

    public static TheoryData<string> TreasuryReadEndpoints => new()
    {
        { "/api/v1/cash-accounts" },
        { "/api/v1/cash-accounts/1" },
        { "/api/v1/cash-entries" },
        { "/api/v1/cash-entries/fee-members" },
        { "/api/v1/cash-entries/1" },
        { "/api/v1/ledger-categories" },
        { "/api/v1/ledger-categories/next-sort-order" },
        { "/api/v1/ledger-categories/1" },
        { "/api/v1/category-rules" },
        { "/api/v1/ledger-movements" },
        { "/api/v1/ledger-movements/pending" },
        { "/api/v1/account-statement?range=year" },
        { "/api/v1/ledger/export?from=2027-01-01&to=2027-03-31" },
        { "/api/v1/ledger/export/summary?from=2027-01-01&to=2027-03-31" },
    };

    [Theory]
    [MemberData(nameof(TreasuryReadEndpoints))]
    public async Task SecretaryAndPresident_CanReadLedger(string url)
    {
        foreach (var role in new[] { AppRole.Secretary, AppRole.President })
        {
            using var fixture = new ApiFixture();
            var member = await fixture.AddMemberAsync(role: role);
            using var client = fixture.AuthenticatedClient(member.Id);

            var response = await LedgerApiHelper.GetAsync(client, url);

            Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
