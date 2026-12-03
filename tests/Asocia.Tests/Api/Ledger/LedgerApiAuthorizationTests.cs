using System.Net;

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
    public async Task Secretary_CannotOpenCash()
    {
        using var fixture = new ApiFixture();
        var secretary = await LedgerApiHelper.AddSecretaryAsync(fixture);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await LedgerApiHelper.GetAsync(client, "/api/v1/cash-entries");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
