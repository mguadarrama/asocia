using System.Net;
using Asocia.Core.Banking;

namespace Asocia.Tests.Api.Banking;

// Endpoints de /api/v1/reconciliation: la pantalla Revisar ingresos. Datos
// inventados; «hoy» en los tests es 2027-04-01.
public sealed class ReconciliationApiTests
{
    private const string MemberFirstName = "Núria";
    private const string MemberLastName = "Sala Roig";
    private const string PayerDetails = "NURIA SALA ROIG";

    [Fact]
    public async Task List_ReturnsThePendingIncomeWithSuggestions()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client, $"/api/v1/reconciliation?accountId={account.Id}");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal(account.Id, body.RootElement.GetProperty("accountId").GetInt32());
        Assert.Equal(1, body.RootElement.GetProperty("totalPending").GetInt32());
        Assert.Equal(25, body.RootElement.GetProperty("pageSize").GetInt32());

        var rows = body.RootElement.GetProperty("rows");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal("2027-02-20", rows[0].GetProperty("transaction").GetProperty("bookingDate").GetString());

        var suggestion = rows[0].GetProperty("suggestions")[0];
        Assert.Equal(member.Id, suggestion.GetProperty("memberId").GetInt32());
        Assert.Equal("Núria Sala Roig", suggestion.GetProperty("memberName").GetString());
        Assert.True(suggestion.GetProperty("hasMonthlyFee").GetBoolean());
        Assert.Equal("2027-02-01", suggestion.GetProperty("suggestedMonth").GetString());
        Assert.True(suggestion.GetProperty("monthChoices").GetArrayLength() > 0);
        Assert.Equal("High", suggestion.GetProperty("confidence").GetString());
    }

    [Fact]
    public async Task Confirm_PaysTheSuggestedMonth()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new { memberId = member.Id, learnAlias = false },
            csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal("Matched", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("Núria Sala Roig", body.RootElement.GetProperty("memberName").GetString());
        Assert.Contains(
            "2027-02",
            body.RootElement.GetProperty("concepts")[0].GetString(),
            StringComparison.Ordinal);

        var payments = await BankingApiHelper.PaymentsOfTransactionAsync(fixture, transaction.Id);
        var payment = Assert.Single(payments);
        Assert.Equal(150m, payment.Amount);
        Assert.Equal(new DateOnly(2027, 2, 20), payment.PaidOn);

        var saved = await BankingApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Equal(BankTransactionStatus.Matched, saved!.Status);
        Assert.Equal(treasurer.Id, saved.ReviewedByMemberId);
    }

    [Fact]
    public async Task Undo_RemovesThePaymentAndReturnsTheIncomeToUnreviewed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var confirm = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new { memberId = member.Id },
            csrf);
        confirm.EnsureSuccessStatusCode();

        var undo = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/undo",
            body: null,
            csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(undo);
        Assert.Equal("Unreviewed", body.RootElement.GetProperty("status").GetString());
        Assert.Empty(await BankingApiHelper.PaymentsOfTransactionAsync(fixture, transaction.Id));
        var saved = await BankingApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Equal(BankTransactionStatus.Unreviewed, saved!.Status);
        Assert.Null(saved.ReviewedByMemberId);
    }

    [Fact]
    public async Task Confirm_WithOverpayment_Returns409UnlessAllowed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var (member, charges) = await BankingApiHelper.SeedMemberWithChargesAsync(fixture, 50m);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 100m, details: "PAGAMENT INVENTAT");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var rejected = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new
            {
                memberId = member.Id,
                chargeIds = new[] { charges[0].Id },
                allowOverpayment = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(rejected);
        Assert.Equal("banking.overpayment", problem.RootElement.GetProperty("code").GetString());
        Assert.Empty(await BankingApiHelper.PaymentsOfTransactionAsync(fixture, transaction.Id));

        var accepted = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new
            {
                memberId = member.Id,
                chargeIds = new[] { charges[0].Id },
                allowOverpayment = true,
            },
            csrf);

        accepted.EnsureSuccessStatusCode();
        var payment = Assert.Single(
            await BankingApiHelper.PaymentsOfTransactionAsync(fixture, transaction.Id));
        Assert.Equal(100m, payment.Amount);
    }

    [Fact]
    public async Task Confirm_SplitsTheAmountBetweenSeveralCharges()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var (member, charges) = await BankingApiHelper.SeedMemberWithChargesAsync(fixture, 50m, 50m);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 100m, details: "PAGAMENT INVENTAT");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new
            {
                memberId = member.Id,
                chargeIds = charges.Select(c => c.Id).ToArray(),
            },
            csrf);

        response.EnsureSuccessStatusCode();
        var payments = await BankingApiHelper.PaymentsOfTransactionAsync(fixture, transaction.Id);
        Assert.Equal(2, payments.Count);
        Assert.All(payments, payment => Assert.Equal(50m, payment.Amount));
    }

    [Fact]
    public async Task Confirm_AlreadyReviewed_Returns409()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            status: BankTransactionStatus.Matched,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new { memberId = member.Id },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "banking.transaction_already_reviewed",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Confirm_UnknownTransaction_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            "/api/v1/reconciliation/9999/confirm",
            new { memberId = member.Id },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "banking.transaction_not_found",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Confirm_WithoutMember_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(fixture, account.Id, 60m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/confirm",
            new { },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("memberId")[0].GetString());
    }

    [Fact]
    public async Task NotAFee_SetsTheStatus()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture, account.Id, 80m, details: "INGRES EMPRESA INVENTADA");
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/not-a-fee",
            body: null,
            csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal("NotAFee", body.RootElement.GetProperty("status").GetString());
        var saved = await BankingApiHelper.FindTransactionAsync(fixture, transaction.Id);
        Assert.Equal(BankTransactionStatus.NotAFee, saved!.Status);
    }

    [Fact]
    public async Task Ignore_SetsTheStatusAndUndoRestoresIt()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(fixture, account.Id, 15m);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var ignore = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/ignore",
            body: null,
            csrf);
        using (var body = await BankingApiHelper.ReadJsonAsync(ignore))
        {
            Assert.Equal("Ignored", body.RootElement.GetProperty("status").GetString());
        }

        var undo = await BankingApiHelper.PostAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/undo",
            body: null,
            csrf);
        using var undone = await BankingApiHelper.ReadJsonAsync(undo);
        Assert.Equal("Unreviewed", undone.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ConfirmAll_ConfirmsTheDecisiveSuggestions()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client,
            "/api/v1/reconciliation/confirm-all",
            new { accountId = account.Id },
            csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal(1, body.RootElement.GetProperty("confirmed").GetInt32());
        Assert.Equal(0, body.RootElement.GetProperty("skipped").GetInt32());
    }

    [Fact]
    public async Task ConfirmAll_WithoutAccount_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        var response = await BankingApiHelper.PostAsync(
            client, "/api/v1/reconciliation/confirm-all", new { }, csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("accountId")[0].GetString());
    }

    [Fact]
    public async Task SearchMembers_FindsTheMemberForAManualAssignment()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var member = await BankingApiHelper.SeedMonthlyMemberAsync(
            fixture, amount: 150m, firstName: MemberFirstName, lastName: MemberLastName);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        var transaction = await BankingApiHelper.SeedTransactionAsync(
            fixture,
            account.Id,
            150m,
            details: PayerDetails,
            bookingDate: new DateOnly(2027, 2, 20));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client,
            $"/api/v1/reconciliation/{transaction.Id}/members?accountId={account.Id}&q=Nuria");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.True(body.RootElement.GetProperty("transactionOnPage").GetBoolean());
        var members = body.RootElement.GetProperty("members");
        Assert.Equal(1, members.GetArrayLength());
        Assert.Equal(member.Id, members[0].GetProperty("memberId").GetInt32());
        Assert.True(members[0].GetProperty("hasMonthlyFee").GetBoolean());
    }

    [Fact]
    public async Task GetDone_UnknownTransaction_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(
            client, "/api/v1/reconciliation/9999/done");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "banking.transaction_not_found",
            problem.RootElement.GetProperty("code").GetString());
    }
}
