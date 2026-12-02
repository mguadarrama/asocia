using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Tests.Members;
using Asocia.Tests.Support;

namespace Asocia.Tests.Banking.Pages;

// Buscador «Otro socio» sin htmx: el GET del formulario tiene que devolver la
// página completa con los resultados, como antes de mover la lógica a
// servicios.
public sealed class ReconcileSearchNoJsTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task SearchMembers_WithoutHtmx_ReturnsFullPageWithResults()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "marta@example.org", firstName: "Marta",
            lastName: "Puig Soler", number: 112);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 60m, BankTransactionStatus.Unreviewed,
            movement: "TRANSFER", details: "QUOTA 2027 SOCI 112");

        var response = await MembersTestHelper.SendAsync(
            client,
            HttpMethod.Get,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&accountId={accountId}&page=1&q=Marta",
            treasurerId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Marta Puig Soler", html, StringComparison.Ordinal);
        Assert.Contains("QUOTA 2027 SOCI 112", html, StringComparison.Ordinal);
        _ = memberId;
    }
}
