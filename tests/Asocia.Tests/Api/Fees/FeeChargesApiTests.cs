using System.Net;
using System.Text.Json;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Fees;

// Endpoints de /api/v1/fee-charges. «Hoy» en los tests es 2027-04-01 y los
// datos son inventados.
public sealed class FeeChargesApiTests
{
    [Fact]
    public async Task List_ReturnsRowsAndTotals()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "socia@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, "/api/v1/fee-charges?status=all");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal("all", body.RootElement.GetProperty("status").GetString());
        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal("Marta Puig Soler", rows[0].GetProperty("memberName").GetString());
        Assert.Equal("Pending", rows[0].GetProperty("status").GetString());
        Assert.True(rows[0].GetProperty("overdue").GetBoolean());
        var totals = body.RootElement.GetProperty("totals");
        Assert.Equal(1, totals.GetProperty("count").GetInt32());
        Assert.Equal(60m, totals.GetProperty("pending").GetDecimal());
        Assert.Equal(1, body.RootElement.GetProperty("feeTypes").GetArrayLength());
    }

    [Fact]
    public async Task Get_ReturnsChargeWithItsPayments()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 20m);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, $"/api/v1/fee-charges/{charge.Id}");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(charge.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal(20m, body.RootElement.GetProperty("paid").GetDecimal());
        Assert.Equal(40m, body.RootElement.GetProperty("pending").GetDecimal());
        Assert.Equal("PartiallyPaid", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("payments").GetArrayLength());
        Assert.Equal(
            "2027-02-15",
            body.RootElement.GetProperty("payments")[0].GetProperty("paidOn").GetString());
    }

    [Fact]
    public async Task Get_UnknownCharge_ReturnsChargeNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(client, "/api/v1/fee-charges/9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.charge_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_Returns201AndSavesTheCharge()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(
            fixture, name: "Cuota de entrada", kind: FeeKind.Entry, period: FeePeriod.None);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges",
            new
            {
                memberId = member.Id,
                feeTypeId = feeType.Id,
                amount = 30m,
                dueDate = "2027-05-01",
                concept = "Cuota de entrada inventada",
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var id = body.RootElement.GetProperty("id").GetInt32();
        var saved = await FeesApiHelper.FindChargeAsync(fixture, id);
        Assert.NotNull(saved);
        Assert.Equal(30m, saved!.Amount);
        Assert.Null(saved.PeriodStart);
    }

    [Fact]
    public async Task Create_MissingFields_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client, "/api/v1/fee-charges", new { }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal("required", errors.GetProperty("memberId")[0].GetString());
        Assert.Equal("required", errors.GetProperty("feeTypeId")[0].GetString());
        Assert.Equal("required", errors.GetProperty("amount")[0].GetString());
        Assert.Equal("required", errors.GetProperty("dueDate")[0].GetString());
        Assert.Equal("required", errors.GetProperty("concept")[0].GetString());
    }

    [Fact]
    public async Task Create_WithPeriodicType_Returns400FeeTypeMustNotBePeriodic()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges",
            new
            {
                memberId = member.Id,
                feeTypeId = feeType.Id,
                amount = 30m,
                dueDate = "2027-05-01",
                concept = "Cuota suelta inventada",
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "fees.fee_type_must_not_be_periodic",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_UnknownMember_Returns404MemberNotFound()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(
            fixture, name: "Cuota de entrada", kind: FeeKind.Entry, period: FeePeriod.None);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges",
            new
            {
                memberId = 9999,
                feeTypeId = feeType.Id,
                amount = 30m,
                dueDate = "2027-05-01",
                concept = "Cuota suelta inventada",
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.member_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Generate_CreatesChargesForThePeriod()
    {
        using var fixture = new ApiFixture();
        await fixture.AddMemberAsync(email: "socia1@example.org");
        await fixture.AddMemberAsync(email: "socia2@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await fixture.AddMemberAsync(
            email: "tesorera@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges/generate",
            new
            {
                feeTypeId = feeType.Id,
                periodStart = "2027-04-01",
                amount = 60m,
                dueDate = "2027-04-10",
                concept = "Cuota abril 2027",
            },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("created").GetInt32());
        Assert.Equal(0, body.RootElement.GetProperty("alreadyExisted").GetInt32());
    }

    [Fact]
    public async Task Generate_UnknownPeriod_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges/generate",
            new
            {
                feeTypeId = feeType.Id,
                periodStart = "2027-01-15",
                amount = 60m,
                dueDate = "2027-01-10",
                concept = "Periodo inventado",
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "not_found",
            problem.RootElement.GetProperty("errors").GetProperty("periodStart")[0].GetString());
    }

    [Fact]
    public async Task Cancel_Returns204AndMarksTheChargeCancelled()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/cancel",
            new { reason = "Error de alta inventado" },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await FeesApiHelper.FindChargeAsync(fixture, charge.Id);
        Assert.NotNull(saved!.CancelledAtUtc);
        Assert.Equal("Error de alta inventado", saved.CancelReason);
    }

    [Fact]
    public async Task Cancel_AlreadyCancelled_Returns409ChargeAlreadyCancelled()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/cancel",
            new { reason = "Primera anulacion inventada" },
            csrf);
        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/cancel",
            new { reason = "Segunda anulacion inventada" },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "fees.charge_already_cancelled",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cancel_WithPayments_Returns409AndKeepsTheCharge()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 10);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/cancel",
            new { reason = "Anulacion inventada" },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "fees.charge_has_payments",
            problem.RootElement.GetProperty("code").GetString());
        var saved = await FeesApiHelper.FindChargeAsync(fixture, charge.Id);
        Assert.Null(saved!.CancelledAtUtc);
    }

    [Fact]
    public async Task Cancel_EmptyReason_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/cancel",
            new { reason = "" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("reason")[0].GetString());
    }

    [Fact]
    public async Task PaymentForm_ReturnsSuggestedAmountAndToday()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 20m);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, $"/api/v1/fee-charges/{charge.Id}/payment-form");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(40m, body.RootElement.GetProperty("suggestedAmount").GetDecimal());
        Assert.Equal("2027-04-01", body.RootElement.GetProperty("today").GetString());
        Assert.Equal(
            charge.Id,
            body.RootElement.GetProperty("charge").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task PaymentForm_UnknownCharge_ReturnsChargeNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, "/api/v1/fee-charges/9999/payment-form");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.charge_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task RecordPayment_Returns201AndSavesThePayment()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/payments",
            new
            {
                amount = 20m,
                paidOn = "2027-04-01",
                method = "Cash",
                notes = "Pago inventado",
                allowOverpayment = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await FeesApiHelper.ReadJsonAsync(response);
        var paymentId = body.RootElement.GetProperty("id").GetInt32();
        var payment = await FeesApiHelper.FindPaymentAsync(fixture, paymentId);
        Assert.NotNull(payment);
        Assert.Equal(20m, payment!.Amount);
        Assert.Equal(PaymentMethod.Cash, payment.Method);
        Assert.Equal(treasurer.Id, payment.RecordedByMemberId);
    }

    [Fact]
    public async Task RecordPayment_Overpayment_Returns409Overpayment()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 50m);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/payments",
            new
            {
                amount = 20m,
                paidOn = "2027-04-01",
                method = "Cash",
                allowOverpayment = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.overpayment", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task RecordPayment_UnknownCharge_ReturnsChargeNotFound()
    {
        using var fixture = new ApiFixture();
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            "/api/v1/fee-charges/9999/payments",
            new
            {
                amount = 20m,
                paidOn = "2027-04-01",
                method = "Cash",
                allowOverpayment = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.charge_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task RecordPayment_InvalidAmount_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/payments",
            new { amount = 0m, paidOn = "2027-04-01", method = "Cash" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "positive",
            problem.RootElement.GetProperty("errors").GetProperty("amount")[0].GetString());
    }

    [Fact]
    public async Task RemovePayment_Returns204AndDeletesThePayment()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var payment = await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 20m);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.DeleteAsync(
            client, $"/api/v1/fee-charges/{charge.Id}/payments/{payment.Id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await FeesApiHelper.FindPaymentAsync(fixture, payment.Id));
    }

    [Fact]
    public async Task RemovePayment_BankPayment_Returns409BankPayment()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var payment = await FeesApiHelper.SeedBankPaymentAsync(fixture, charge.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.DeleteAsync(
            client, $"/api/v1/fee-charges/{charge.Id}/payments/{payment.Id}", csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.bank_payment", problem.RootElement.GetProperty("code").GetString());
        Assert.NotNull(await FeesApiHelper.FindPaymentAsync(fixture, payment.Id));
    }

    [Fact]
    public async Task RemovePayment_UnknownPayment_Returns204LikeThePage()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.DeleteAsync(
            client, $"/api/v1/fee-charges/{charge.Id}/payments/9999", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task UndoReconciliation_Returns204AndRemovesTheBankPayment()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var payment = await FeesApiHelper.SeedBankPaymentAsync(fixture, charge.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/payments/{payment.Id}/undo-reconciliation",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await FeesApiHelper.FindPaymentAsync(fixture, payment.Id));
    }

    [Fact]
    public async Task UndoReconciliation_ManualPayment_Returns404PaymentNotFound()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        var charge = await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var payment = await FeesApiHelper.SeedPaymentAsync(fixture, charge.Id, amount: 20m);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await FeesApiHelper.GetCsrfAsync(client);

        var response = await FeesApiHelper.PostAsync(
            client,
            $"/api/v1/fee-charges/{charge.Id}/payments/{payment.Id}/undo-reconciliation",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.payment_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ByMember_ReturnsRowsAndTotalPending()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "socia@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, $"/api/v1/fee-charges/by-member/{member.Id}");

        using var body = await FeesApiHelper.ReadJsonAsync(response);
        Assert.Equal(member.Id, body.RootElement.GetProperty("memberId").GetInt32());
        Assert.Equal("Marta Puig Soler", body.RootElement.GetProperty("memberName").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(60m, body.RootElement.GetProperty("totalPending").GetDecimal());
    }

    [Fact]
    public async Task ByMember_SystemAccount_ReturnsMemberNotFound()
    {
        using var fixture = new ApiFixture();
        var system = await fixture.AddMemberAsync(
            email: "tecnica@example.org", systemAccount: true);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, $"/api/v1/fee-charges/by-member/{system.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("fees.member_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Export_ReturnsTheSameFilteredRowsAsCsv()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(email: "socia@example.org");
        var feeType = await FeesApiHelper.SeedFeeTypeAsync(fixture);
        await FeesApiHelper.SeedChargeAsync(fixture, member.Id, feeType.Id);
        var treasurer = await FeesApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await FeesApiHelper.GetAsync(
            client, "/api/v1/fee-charges/export?status=all");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "cuotas.csv",
            response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "");
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("MemberNumber;Member;FeeType", csv);
        Assert.Contains("Marta Puig Soler", csv);
        Assert.Contains(";Pendiente", csv);
    }
}
