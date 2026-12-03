using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Fees;

// Las cuotas mensuales se generan con un POST explicito, nunca al leer. «Hoy»
// en los tests es 2027-04-01 y los datos son inventados.
public sealed class FeeChargesEnsureDueApiTests
{
    // Socio con cuota mensual desde diciembre de 2026. El servicio diario
    // genera tambien el mes siguiente por adelantado: diciembre a mayo.
    private static async Task<Member> SeedMonthlyMemberAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = TestData.FeeType(
            name: $"Cuota mensual {Guid.NewGuid():N}",
            period: FeePeriod.Monthly,
            defaultAmount: 60m);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = TestData.Member(
            email: $"mensual-{Guid.NewGuid():N}@example.org",
            joinedOn: new DateOnly(2026, 12, 1),
            time: fixture.Time);
        member.RecurringFeeTypeId = feeType.Id;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member;
    }

    private static async Task<int> CountChargesAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges.CountAsync();
    }

    [Fact]
    public async Task List_DoesNotCreateTheMissingMonthlyCharges()
    {
        using var fixture = new ApiFixture();
        await SeedMonthlyMemberAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, "/api/v1/fee-charges?status=all");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(0, body.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(0, await CountChargesAsync(fixture));
    }

    [Fact]
    public async Task EnsureDue_CreatesTheMissingCharges_AndReturnsHowMany()
    {
        using var fixture = new ApiFixture();
        await SeedMonthlyMemberAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client, "/api/v1/fee-charges/ensure-due", body: null, csrf);

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(6, body.RootElement.GetProperty("created").GetInt32());
        Assert.Equal(6, await CountChargesAsync(fixture));
    }

    [Fact]
    public async Task EnsureDue_IsIdempotent()
    {
        using var fixture = new ApiFixture();
        await SeedMonthlyMemberAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var first = await FeesApiHelper.PostAsync(
            client, "/api/v1/fee-charges/ensure-due", body: null, csrf);
        first.EnsureSuccessStatusCode();

        var second = await FeesApiHelper.PostAsync(
            client, "/api/v1/fee-charges/ensure-due", body: null, csrf);

        using var body = await FeesApiHelper.ReadJsonAsync(second);
        Assert.Equal(0, body.RootElement.GetProperty("created").GetInt32());
        Assert.Equal(6, await CountChargesAsync(fixture));
    }

    [Fact]
    public async Task EnsureDue_WithoutCsrf_Returns400()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.PostAsync(
            client, "/api/v1/fee-charges/ensure-due", body: null, csrf: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("csrf.invalid", problem.RootElement.GetProperty("code").GetString());
    }
}
