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
        Assert.NotEqual(otherCharge.Id, rows[0].GetProperty("id").GetInt32());
        Assert.Equal(60m, body.RootElement.GetProperty("totalPending").GetDecimal());
    }

    [Fact]
    public async Task Member_DoesNotGetPaymentDetailsNorTheirNotes()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id, amount: 60m);
        await FeesApiHelper.SeedPaymentAsync(
            fixture,
            charge.Id,
            amount: 20m,
            notes: "Nota inventada que no debe salir");
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Nota inventada", json, StringComparison.Ordinal);
        Assert.DoesNotContain("notes", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("payments", json, StringComparison.OrdinalIgnoreCase);

        using var body = JsonDocument.Parse(json);
        var row = body.RootElement.GetProperty("rows")[0];
        Assert.Equal(20m, row.GetProperty("paid").GetDecimal());
        Assert.Equal(40m, row.GetProperty("pending").GetDecimal());
        Assert.Equal("2027-01-01", row.GetProperty("periodStart").GetString());
        Assert.Equal("2027-03-31", row.GetProperty("dueDate").GetString());
        Assert.Equal("PartiallyPaid", row.GetProperty("status").GetString());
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
