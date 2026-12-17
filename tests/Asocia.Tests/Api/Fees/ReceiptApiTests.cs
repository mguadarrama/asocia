using System.Net;
using System.Text.Json;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Fees;

// Recibos por API: el socio descarga solo los suyos (PDF generado en el
// servidor), Tesorería los ve, descarga, anula con motivo y emite los
// pendientes. Errores con código, nunca con frases.
public sealed class ReceiptApiTests
{
    [Fact]
    public async Task Member_DownloadsOwnReceiptPdf()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var (chargeId, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, $"/api/v1/receipts/{receipt.Id}/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.Equal("attachment", disposition?.DispositionType);
        Assert.Equal($"recibo-{receipt.Number}.pdf", disposition?.FileName?.Trim('"'));
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1000);
        Assert.NotEqual(0, chargeId);
    }

    [Fact]
    public async Task Member_CannotDownloadAnotherMembersReceipt()
    {
        using var fixture = new ApiFixture();
        var owner = await fixture.AddMemberAsync(email: "duena@example.org");
        var other = await fixture.AddMemberAsync(email: "otra@example.org");
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, owner.Id);
        using var client = fixture.AuthenticatedClient(other.Id);

        var response = await FeesApiHelper.GetAsync(client, $"/api/v1/receipts/{receipt.Id}/pdf");

        // 404 y no 403: no se confirma que el recibo exista.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.receipt_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Member_SeesReceiptSummaryOnMyFees()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/me/fees");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var row = body.RootElement.GetProperty("rows")[0];
        var summary = row.GetProperty("receipt");
        Assert.Equal(receipt.Id, summary.GetProperty("id").GetInt32());
        Assert.Equal(receipt.Number, summary.GetProperty("number").GetString());
        Assert.Equal("Issued", summary.GetProperty("status").GetString());
    }

    [Fact]
    public async Task LegacyPaidCharge_HasNoReceipt_UntilEmitPending()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id, amount: 60m);
        // Pago directo en la base, como antes de existir los recibos.
        await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 60m);
        using var memberClient = fixture.AuthenticatedClient(member.Id);

        var before = await FeesApiHelper.GetAsync(memberClient, "/api/v1/me/fees");
        using (var body = await FeesApiHelper.ReadJsonAsync(before))
        {
            Assert.Equal(
                JsonValueKind.Null,
                body.RootElement.GetProperty("rows")[0].GetProperty("receipt").ValueKind);
        }

        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var treasuryClient = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(treasuryClient);
        var emit = await FeesApiHelper.PostAsync(
            treasuryClient, "/api/v1/fee-charges/emit-pending-receipts", body: null, csrf);
        Assert.Equal(HttpStatusCode.OK, emit.StatusCode);
        using (var body = await FeesApiHelper.ReadJsonAsync(emit))
        {
            Assert.Equal(1, body.RootElement.GetProperty("emitted").GetInt32());
        }

        var after = await FeesApiHelper.GetAsync(memberClient, "/api/v1/me/fees");
        using var afterBody = await FeesApiHelper.ReadJsonAsync(after);
        Assert.Equal(
            "Issued",
            afterBody.RootElement.GetProperty("rows")[0]
                .GetProperty("receipt").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Treasury_GetsAndCancelsReceipt()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var get = await FeesApiHelper.GetAsync(client, $"/api/v1/receipts/{receipt.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using (var body = await FeesApiHelper.ReadJsonAsync(get))
        {
            var root = body.RootElement;
            Assert.Equal(receipt.Number, root.GetProperty("number").GetString());
            Assert.Equal("Issued", root.GetProperty("status").GetString());
            Assert.Equal(60m, root.GetProperty("amount").GetDecimal());
            Assert.Equal("Marta Puig Soler", root.GetProperty("memberName").GetString());
        }

        var csrf = await FeesApiHelper.GetCsrfAsync(client);
        var cancel = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/receipts/{receipt.Id}/cancel",
            new { reason = "Duplicado en caja" },
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);

        var after = await FeesApiHelper.GetAsync(client, $"/api/v1/receipts/{receipt.Id}");
        using var afterBody = await FeesApiHelper.ReadJsonAsync(after);
        Assert.Equal("Cancelled", afterBody.RootElement.GetProperty("status").GetString());
        Assert.Equal(
            "Duplicado en caja",
            afterBody.RootElement.GetProperty("cancelReason").GetString());
        Assert.True(afterBody.RootElement.GetProperty("isManualCancellation").GetBoolean());
    }

    [Fact]
    public async Task Cancel_WithoutReason_FailsValidation()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client, $"/api/v1/receipts/{receipt.Id}/cancel", new { reason = "  " }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Contains(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("reason")[0].GetString());
    }

    [Fact]
    public async Task Cancel_AlreadyCancelled_IsConflict()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var first = await FeesApiHelper.PostAsync(
            client, $"/api/v1/receipts/{receipt.Id}/cancel", new { reason = "Errata" }, csrf);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        var second = await FeesApiHelper.PostAsync(
            client, $"/api/v1/receipts/{receipt.Id}/cancel", new { reason = "Otra vez" }, csrf);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(second);
        Assert.Equal(
            "fees.receipt_already_cancelled",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Secretary_SeesReceipt_ButCannotCancel()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "mia@example.org");
        var secretary = await fixture.AddMemberAsync(
            email: "secretaria@example.org", role: AppRole.Secretary);
        var (_, receipt) = await SeedPaidChargeWithReceiptAsync(fixture, member.Id);
        using var client = fixture.AuthenticatedClient(secretary.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var get = await FeesApiHelper.GetAsync(client, $"/api/v1/receipts/{receipt.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);

        var cancel = await FeesApiHelper.PostAsync(
            client, $"/api/v1/receipts/{receipt.Id}/cancel", new { reason = "Errata" }, csrf);
        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
    }

    [Fact]
    public async Task UnknownReceipt_IsNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/receipts/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.receipt_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    // Cuota pagada del todo a través del servicio (emite el recibo solo).
    private static async Task<(int ChargeId, Receipt Receipt)> SeedPaidChargeWithReceiptAsync(
        ApiFixture fixture, int memberId)
    {
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, memberId, feeType.Id, amount: 60m);

        using (var scope = fixture.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RecordPaymentAsync(
                charge.Id, 60m, new DateOnly(2027, 3, 20), PaymentMethod.BankTransfer);
        }

        using var scope2 = fixture.Services.CreateScope();
        var db = scope2.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var receipt = await db.Receipts
            .AsNoTracking()
            .SingleAsync(r => r.FeeChargeId == charge.Id);
        return (charge.Id, receipt);
    }
}
