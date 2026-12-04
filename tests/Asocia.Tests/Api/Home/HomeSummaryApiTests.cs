using System.Net;
using System.Text.Json;
using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Home;

// GET /api/v1/home/summary: cada rol recibe solo sus bloques. El resumen se
// calcula con los servicios reales sobre una base de datos temporal, así que
// estas pruebas también fijan qué cifras alimentan cada bloque.
public sealed class HomeSummaryApiTests
{
    // El FakeTimeProvider de la fábrica empieza el 2027-04-01 a las 12:00 UTC.
    private static readonly DateOnly Today = new(2027, 4, 1);

    private static readonly string[] BlockNames =
        ["member", "treasury", "secretary", "accounts", "admin"];

    [Fact]
    public async Task Member_OnlyReceivesOwnBlock()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        await SeedChargeAsync(fixture, member.Id, amount: 15m, dueDate: Today.AddDays(-5), paid: 5m);
        using var client = fixture.AuthenticatedClient(member.Id);

        var body = await GetSummaryAsync(client);

        var block = body.GetProperty("member");
        Assert.Equal(1, block.GetProperty("pendingCount").GetInt32());
        Assert.Equal(10m, block.GetProperty("pendingAmount").GetDecimal());
        AssertOnlyBlocks(body, "member");
    }

    [Fact]
    public async Task Treasurer_ReceivesTreasuryButNotSecretary()
    {
        using var fixture = new ApiFixture();
        var treasurer = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        var member = await fixture.AddMemberAsync(email: "socia-tesoreria@example.org");
        await SeedChargeAsync(fixture, member.Id, amount: 15m, dueDate: Today.AddDays(-5));
        await SeedBankAsync(fixture, importedAtUtc: new DateTime(2027, 3, 30, 8, 15, 0, DateTimeKind.Utc));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var body = await GetSummaryAsync(client);

        var treasury = body.GetProperty("treasury");
        Assert.Equal(1, treasury.GetProperty("incomesToReview").GetInt32());
        Assert.Equal(2, treasury.GetProperty("unclassifiedMovements").GetInt32());
        Assert.Equal(1, treasury.GetProperty("overdueCharges").GetInt32());
        Assert.Equal(15m, treasury.GetProperty("overdueAmount").GetDecimal());
        Assert.Equal(
            new DateTime(2027, 3, 30, 8, 15, 0, DateTimeKind.Utc),
            treasury.GetProperty("lastImportAtUtc").GetDateTime());

        AssertOnlyBlocks(body, "member", "treasury");
    }

    [Fact]
    public async Task Secretary_ReceivesRegistryAndAccountsButNotTreasury()
    {
        using var fixture = new ApiFixture();
        var secretary = await fixture.AddMemberAsync(role: AppRole.Secretary);

        await SeedMemberAsync(
            fixture, "alta-reciente@example.org", joinedOn: Today.AddDays(-3));
        await SeedMemberAsync(
            fixture, "baja-reciente@example.org", leftOn: Today.AddDays(-5));
        await SeedMemberAsync(
            fixture, "sin-correo@example.org", joinedOn: new DateOnly(2026, 1, 10), withoutEmail: true);
        await SeedMemberAsync(
            fixture, "exsocia-antigua@example.org", leftOn: Today.AddYears(-6));
        await SeedPrivacyAsync(fixture, years: 5);
        await SeedOutboxAsync(fixture, OutboxStatus.Failed, "invitation");
        await SeedChargeAsync(fixture, secretary.Id, amount: 40m, dueDate: Today.AddDays(-1));

        using var client = fixture.AuthenticatedClient(secretary.Id);

        var body = await GetSummaryAsync(client);

        var block = body.GetProperty("secretary");
        Assert.Equal(1, block.GetProperty("joinedLast30Days").GetInt32());
        Assert.Equal(1, block.GetProperty("leftLast30Days").GetInt32());
        Assert.Equal(1, block.GetProperty("activeWithoutEmail").GetInt32());
        Assert.Equal(1, block.GetProperty("failedInvitations").GetInt32());
        Assert.Equal(1, block.GetProperty("pendingAnonymizations").GetInt32());
        Assert.Equal(40m, body.GetProperty("accounts").GetProperty("pendingToCollect").GetDecimal());

        AssertOnlyBlocks(body, "member", "secretary", "accounts");
    }

    [Fact]
    public async Task President_ReceivesAccountsButNoMemberRegistry()
    {
        using var fixture = new ApiFixture();
        var president = await fixture.AddMemberAsync(role: AppRole.President);
        var member = await fixture.AddMemberAsync(email: "socia-presidencia@example.org");
        await SeedChargeAsync(fixture, member.Id, amount: 60m, dueDate: Today.AddDays(-1));
        using var client = fixture.AuthenticatedClient(president.Id);

        var body = await GetSummaryAsync(client);

        var accounts = body.GetProperty("accounts");
        Assert.Equal(0m, accounts.GetProperty("bankBalance").GetDecimal());
        Assert.Equal(0m, accounts.GetProperty("cashBalance").GetDecimal());
        Assert.Equal(60m, accounts.GetProperty("pendingToCollect").GetDecimal());

        AssertOnlyBlocks(body, "member", "accounts");
    }

    [Fact]
    public async Task Admin_ReceivesEveryBlockAndTheOutboxFigures()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        await SeedPrivacyAsync(fixture, years: 5);
        await SeedOutboxAsync(fixture, OutboxStatus.Failed, "invitation");
        await SeedOutboxAsync(fixture, OutboxStatus.Pending, "notice");
        using var client = fixture.AuthenticatedClient(admin.Id);

        var body = await GetSummaryAsync(client);

        var adminBlock = body.GetProperty("admin");
        Assert.Equal(1, adminBlock.GetProperty("failedEmails").GetInt32());
        Assert.Equal(1, adminBlock.GetProperty("pendingEmails").GetInt32());
        AssertOnlyBlocks(body, BlockNames);
    }

    [Fact]
    public async Task SystemAccount_DoesNotReceiveTheMemberBlock()
    {
        using var fixture = new ApiFixture();
        var account = await fixture.AddMemberAsync(
            email: "tecnica@example.org", role: AppRole.Admin, systemAccount: true);
        using var client = fixture.AuthenticatedClient(account.Id);

        var body = await GetSummaryAsync(client);

        Assert.Equal(JsonValueKind.Null, body.GetProperty("member").ValueKind);
        AssertOnlyBlocks(body, "treasury", "secretary", "accounts", "admin");
    }

    [Fact]
    public async Task WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/home/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<JsonElement> GetSummaryAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/home/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static void AssertOnlyBlocks(JsonElement body, params string[] expected)
    {
        foreach (var name in BlockNames)
        {
            var kind = body.GetProperty(name).ValueKind;
            if (expected.Contains(name))
            {
                Assert.Equal(JsonValueKind.Object, kind);
            }
            else
            {
                Assert.Equal(JsonValueKind.Null, kind);
            }
        }
    }

    private static async Task SeedMemberAsync(
        ApiFixture fixture,
        string email,
        DateOnly? joinedOn = null,
        DateOnly? leftOn = null,
        bool withoutEmail = false)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: email, joinedOn: joinedOn);
        member.LeftOn = leftOn;
        if (withoutEmail)
        {
            member.Email = null;
        }

        db.Members.Add(member);
        await db.SaveChangesAsync();
    }

    private static async Task SeedChargeAsync(
        ApiFixture fixture,
        int memberId,
        decimal amount,
        DateOnly dueDate,
        decimal? paid = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var type = TestData.FeeType();
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();

        var charge = TestData.FeeCharge(memberId, type.Id, amount: amount, dueDate: dueDate);
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();

        if (paid is { } value)
        {
            db.FeePayments.Add(TestData.FeePayment(charge.Id, value));
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedBankAsync(ApiFixture fixture, DateTime importedAtUtc)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "extracto-inventado.xls",
            FileSha256 = "home-summary-import",
            ImportedAtUtc = importedAtUtc,
            TotalRows = 3,
            NewRows = 3,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        db.BankTransactions.AddRange(
            Transaction(account.Id, import.Id, 20m, BankTransactionStatus.Unreviewed, "home-1"),
            Transaction(account.Id, import.Id, -5m, BankTransactionStatus.Unreviewed, "home-2"),
            Transaction(account.Id, import.Id, 7m, BankTransactionStatus.NotAFee, "home-3"));
        await db.SaveChangesAsync();
    }

    private static BankTransaction Transaction(
        int accountId,
        int importId,
        decimal amount,
        BankTransactionStatus status,
        string fingerprint) =>
        new()
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = Today.AddDays(-2),
            ValueDate = Today.AddDays(-2),
            Movement = "TRANSFER",
            Details = "Movimiento inventado",
            Amount = amount,
            Status = status,
            Fingerprint = fingerprint,
        };

    private static async Task SeedPrivacyAsync(ApiFixture fixture, int years)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.SingleOrDefaultAsync(s => s.Id == 1);
        if (settings is null)
        {
            settings = new AssociationSettings
            {
                Id = 1,
                Name = "Asocia",
                DefaultCulture = "es",
                TimeZoneId = "Europe/Madrid",
            };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = years;
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    private static async Task SeedOutboxAsync(
        ApiFixture fixture, OutboxStatus status, string category)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var message = TestData.Outbox(EmailPriority.Normal);
        message.Status = status;
        message.Category = category;
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();
    }
}
