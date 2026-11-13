using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

public sealed class FeeChargePagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Generate_Post_CreatesCharges_ShownAsPending_WithTotals()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 2);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Fees/Charges/Generate",
            new Dictionary<string, string?>
            {
                ["FeeTypeId"] = feeTypeId.ToString(),
                ["PeriodStart"] = "2027-01-01",
                ["AmountText"] = "60",
                ["Concept"] = "Cuota anual 2027",
                ["DueDate"] = "2027-03-31",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await ChargesTestHelper.GetStringAsync(client, treasurerId, "/Fees/Charges/Index");
        Assert.Contains("Cuota anual 2027", html, StringComparison.Ordinal);
        Assert.Contains("Pendiente", html, StringComparison.Ordinal);
        Assert.Contains("3 deudas", html, StringComparison.Ordinal);
        Assert.Contains("180,00", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_Twice_DoesNotDuplicate()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 2);

        var fields = new Dictionary<string, string?>
        {
            ["FeeTypeId"] = feeTypeId.ToString(),
            ["PeriodStart"] = "2027-01-01",
            ["AmountText"] = "60",
            ["Concept"] = "Cuota anual 2027",
            ["DueDate"] = "2027-03-31",
        };

        Assert.Equal(HttpStatusCode.Redirect, (await ChargesTestHelper.PostFormAsync(client, treasurerId, "/Fees/Charges/Generate", fields)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await ChargesTestHelper.PostFormAsync(client, treasurerId, "/Fees/Charges/Generate", fields)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(3, await db.FeeCharges.CountAsync());
    }

    [Fact]
    public async Task Generate_Get_ShowsPreview_BeforeConfirming()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 2);

        var html = await ChargesTestHelper.GetStringAsync(
            client, treasurerId, $"/Fees/Charges/Generate?FeeTypeId={feeTypeId}&Year=2027&PeriodStart=2027-01-01");

        Assert.Contains("Se crear", html, StringComparison.Ordinal);
        Assert.Contains("3 deudas", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecordPayment_Cash_ReducesPendingTotal()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 2);
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        var chargeId = await FirstChargeIdAsync(factory.Services);
        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Fees/Charges/RecordPayment?chargeId={chargeId}",
            new Dictionary<string, string?>
            {
                ["AmountText"] = "60",
                ["PaidOn"] = "2027-02-15",
                ["Method"] = PaymentMethod.Cash.ToString(),
                ["Notes"] = "",
                ["AllowOverpayment"] = "false",
            },
            getUrl: $"/Fees/Charges/RecordPayment?chargeId={chargeId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await ChargesTestHelper.GetStringAsync(client, treasurerId, "/Fees/Charges/Index");
        Assert.Contains("120,00", html, StringComparison.Ordinal);
        Assert.DoesNotContain("180,00", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecordPayment_Overpaying_ShowsError_AndKeepsCharge()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 1);
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        var chargeId = await FirstChargeIdAsync(factory.Services);
        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Fees/Charges/RecordPayment?chargeId={chargeId}",
            new Dictionary<string, string?>
            {
                ["AmountText"] = "100",
                ["PaidOn"] = "2027-02-15",
                ["Method"] = PaymentMethod.Cash.ToString(),
                ["AllowOverpayment"] = "false",
            },
            getUrl: $"/Fees/Charges/RecordPayment?chargeId={chargeId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await ChargesTestHelper.ReadHtmlAsync(response);
        Assert.Contains("supera lo pendiente", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await db.FeePayments.CountAsync());
    }

    // Criterio 5: la deuda anulada no cuenta en los totales.
    [Fact]
    public async Task CancelledCharge_DoesNotCount_InIndexTotals()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 2);
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        var chargeId = await FirstChargeIdAsync(factory.Services);
        var cancel = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Fees/Charges/Details?id={chargeId}&handler=Cancel",
            new Dictionary<string, string?> { ["Reason"] = "Generada por error" },
            getUrl: $"/Fees/Charges/Details?id={chargeId}");

        Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);

        var html = await ChargesTestHelper.GetStringAsync(client, treasurerId, "/Fees/Charges/Index");
        Assert.Contains("2 deudas", html, StringComparison.Ordinal);
        Assert.Contains("120,00", html, StringComparison.Ordinal);
        Assert.DoesNotContain("180,00", html, StringComparison.Ordinal);

        var cancelled = await ChargesTestHelper.GetStringAsync(
            client, treasurerId, "/Fees/Charges/Index?Status=cancelled");
        Assert.Contains("Anulada", cancelled, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovePayment_DeletesIt_AndChargeIsPendingAgain()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 1);
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        var chargeId = await FirstChargeIdAsync(factory.Services);
        await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Fees/Charges/RecordPayment?chargeId={chargeId}",
            new Dictionary<string, string?>
            {
                ["AmountText"] = "60",
                ["PaidOn"] = "2027-02-15",
                ["Method"] = PaymentMethod.Cash.ToString(),
                ["AllowOverpayment"] = "false",
            },
            getUrl: $"/Fees/Charges/RecordPayment?chargeId={chargeId}");

        var paymentId = await FirstPaymentIdAsync(factory.Services);
        var remove = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Fees/Charges/Details?id={chargeId}&handler=RemovePayment",
            new Dictionary<string, string?> { ["paymentId"] = paymentId.ToString() },
            getUrl: $"/Fees/Charges/Details?id={chargeId}");

        Assert.Equal(HttpStatusCode.Redirect, remove.StatusCode);

        var html = await ChargesTestHelper.GetStringAsync(client, treasurerId, $"/Fees/Charges/Details?id={chargeId}");
        Assert.Contains("Pendiente", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_ReturnsCsv_WithBomAndSemicolons()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        await SeedActiveMembersAsync(factory.Services, 1);
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        using var request = ChargesTestHelper.Authed(
            HttpMethod.Get, "/Fees/Charges/Index?handler=Export", treasurerId);
        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        Assert.Equal("text/csv; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.Contains("MemberNumber;Member;FeeType;Concept;PeriodStart;", text, StringComparison.Ordinal);
        Assert.Contains("Cuota anual 2027", text, StringComparison.Ordinal);
    }

    // Criterio 7: una secretaria sin rol de tesoreria recibe 403.
    [Theory]
    [InlineData("/Fees/Charges/Index")]
    [InlineData("/Fees/Charges/Generate")]
    [InlineData("/Fees/Charges/Create")]
    public async Task ChargesPages_WithoutTreasuryRole_ReturnsForbidden(string url)
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 50, roles: AppRole.Secretary);

        using var request = ChargesTestHelper.Authed(HttpMethod.Get, url, secretaryId);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Details_WithoutTreasuryRole_ReturnsForbidden()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "vocal@example.org", number: 51);

        using var request = ChargesTestHelper.Authed(HttpMethod.Get, "/Fees/Charges/ByMember?memberId=1", memberId);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Criterio 8: textos en catalan.
    [Fact]
    public async Task Index_WithCatalanCookie_ShowsCatalanTexts()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory);

        using var request = ChargesTestHelper.Authed(HttpMethod.Get, "/Fees/Charges/Index", treasurerId);
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        var html = await ChargesTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Deutes", html, StringComparison.Ordinal);
        Assert.Contains("Qui deu qu", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ByMember_ShowsMemberCharges()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var feeTypeId = await SeedAnnualAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "deudora@example.org", number: 21, joinedOn: new DateOnly(2026, 12, 1));
        await GenerateViaPostAsync(client, treasurerId, feeTypeId);

        var html = await ChargesTestHelper.GetStringAsync(client, treasurerId, $"/Fees/Charges/ByMember?memberId={memberId}");

        Assert.Contains("Deudas del socio", html, StringComparison.Ordinal);
        Assert.Contains("Cuota anual 2027", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateSingle_Post_CreatesEntryCharge_AndShowsDetails()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await SeedTreasurerAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "nueva@example.org", number: 22);
        var entryId = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Fees/Charges/Create",
            new Dictionary<string, string?>
            {
                ["MemberId"] = memberId.ToString(),
                ["FeeTypeId"] = entryId.ToString(),
                ["AmountText"] = "30",
                ["DueDate"] = "2027-05-01",
                ["Concept"] = "Cuota de ingreso",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var details = await ChargesTestHelper.GetStringAsync(
            client, treasurerId, response.Headers.Location?.ToString() ?? "");
        Assert.Contains("Cuota de ingreso", details, StringComparison.Ordinal);
    }

    private static async Task<int> SeedTreasurerAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 99,
            firstName: "Tresorera", lastName: "Junta",
            joinedOn: new DateOnly(2026, 12, 1), roles: AppRole.Treasurer);

    private static async Task<int> SeedAnnualAsync(IServiceProvider services) =>
        await ChargesTestHelper.SeedFeeTypeAsync(services);

    private static async Task SeedActiveMembersAsync(IServiceProvider services, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await MembersTestHelper.SeedMemberAsync(
                services,
                email: $"pagadora{i}@example.org",
                number: i,
                firstName: "Pagadora",
                lastName: $"Exemple {i}",
                joinedOn: new DateOnly(2026, 12, 1));
        }
    }

    private static async Task GenerateViaPostAsync(HttpClient client, int treasurerId, int feeTypeId)
    {
        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Fees/Charges/Generate",
            new Dictionary<string, string?>
            {
                ["FeeTypeId"] = feeTypeId.ToString(),
                ["PeriodStart"] = "2027-01-01",
                ["AmountText"] = "60",
                ["Concept"] = "Cuota anual 2027",
                ["DueDate"] = "2027-03-31",
            });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<int> FirstChargeIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync();
    }

    private static async Task<int> FirstPaymentIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments.OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
    }
}
