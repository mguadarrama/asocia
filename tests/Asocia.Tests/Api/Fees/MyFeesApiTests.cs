using System.Text.Json;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Fees;

// GET /api/v1/me/fees: cada socio ve solo lo suyo y una cuenta tecnica ve
// una lista vacia. No hay ningun id en la entrada.
public sealed class MyFeesApiTests
{
    [Fact]
    public async Task Member_SeesOnlyOwnChargesAndTotalPending()
    {
        using var fixture = new ApiFixture();
        var mine = await fixture.AddMemberAsync(email: "mia@example.org");
        var other = await fixture.AddMemberAsync(email: "otra@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        await FeesApiHelper.SeedChargeAsync(fixture, mine.Id, feeType.Id, amount: 60m);
        var otherCharge = await FeesApiHelper.SeedChargeAsync(
            fixture, other.Id, feeType.Id, amount: 90m);
        using var client = fixture.AuthenticatedClient(mine.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal(mine.Id, rows[0].GetProperty("memberId").GetInt32());
        Assert.NotEqual(otherCharge.Id, rows[0].GetProperty("id").GetInt32());
        Assert.Equal(60m, body.RootElement.GetProperty("totalPending").GetDecimal());
    }

    [Fact]
    public async Task SystemAccount_GetsAnEmptyList()
    {
        using var fixture = new ApiFixture();
        var system = await fixture.AddMemberAsync(
            email: "tecnica@example.org", systemAccount: true);
        using var client = fixture.AuthenticatedClient(system.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(0, body.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(0m, body.RootElement.GetProperty("totalPending").GetDecimal());
    }

    [Fact]
    public async Task MemberWithoutCharges_GetsAnEmptyList()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(0, body.RootElement.GetProperty("rows").GetArrayLength());
    }
}
