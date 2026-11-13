using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

public sealed class MemberAliasReconcileTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Suggestion_ShowsAlias_AndManualSearchFindsByAlias_HtmxAndGet()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "Parella Pere";
            await db.SaveChangesAsync();
        }

        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        _ = chargeId;
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60);

        // La sugerencia muestra el alias junto al nombre.
        var page = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");
        Assert.Contains("Marta Puig Soler", page, StringComparison.Ordinal);
        Assert.Contains("Parella Pere", page, StringComparison.Ordinal);

        // Buscador manual por alias con htmx.
        var htmx = MembersTestHelper.Authed(
            HttpMethod.Get,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&accountId={accountId}&q=Parella",
            treasurerId);
        htmx.Headers.Add("HX-Request", "true");
        var htmxResponse = await client.SendAsync(htmx);
        htmxResponse.EnsureSuccessStatusCode();
        var htmxHtml = await MembersTestHelper.ReadHtmlAsync(htmxResponse);
        Assert.Contains("Marta Puig Soler", htmxHtml, StringComparison.Ordinal);
        Assert.Contains("Parella Pere", htmxHtml, StringComparison.Ordinal);

        // El mismo buscador sin JavaScript (GET normal) también encuentra por alias.
        var plain = await MembersTestHelper.GetStringAsync(
            client, treasurerId,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&accountId={accountId}&q=Parella");
        Assert.Contains("Marta Puig Soler", plain, StringComparison.Ordinal);
        Assert.Contains("Parella Pere", plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManualSearch_ByAlias_EscapesHtml()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 6,
            firstName: "Marta", lastName: "Puig Soler");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "<script>alert(1)</script>";
            await db.SaveChangesAsync();
        }

        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF", "ANONIM", 10);

        var request = MembersTestHelper.Authed(
            HttpMethod.Get,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&accountId={accountId}&q=script",
            treasurerId);
        request.Headers.Add("HX-Request", "true");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("&lt;script&gt;", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alias_DoesNotChangeMatchingScore()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        _ = treasurerId;
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        _ = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60);

        double ScoreWithoutAlias()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var matcher = scope.ServiceProvider.GetRequiredService<IPaymentMatcher>();
            var today = new DateOnly(2027, 4, 1);
            var candidates = ReconciliationCandidates.LoadAsync(db, today).GetAwaiter().GetResult();
            var tx = db.BankTransactions.Single(t => t.Id == transactionId);
            return matcher.Suggest(tx, candidates).FirstOrDefault(b => b.MemberId == memberId)?.Score ?? -1;
        }

        var before = ScoreWithoutAlias();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "Parella Pere Totalment Diferent";
            await db.SaveChangesAsync();
        }

        var after = ScoreWithoutAlias();
        Assert.Equal(before, after);
    }

    private static async Task<int> CreateChargeAsync(
        IServiceProvider services, int memberId, int feeTypeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await service.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        return charge.Id;
    }

    private static async Task<int> SeedAccountAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var existing = await db.BankAccounts.Select(a => a.Id).FirstOrDefaultAsync();
        if (existing != 0)
        {
            return existing;
        }

        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private static async Task<int> SeedTransactionAsync(
        IServiceProvider services, int accountId, string movement, string details, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .FirstOrDefaultAsync();
        if (importId == 0)
        {
            var import = new BankStatementImport
            {
                BankAccountId = accountId,
                OriginalFileName = "moviments.xls",
                FileSha256 = Guid.NewGuid().ToString("N"),
                ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();
            importId = import.Id;
        }

        var transaction = new BankTransaction
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = new DateOnly(2027, 2, 20),
            ValueDate = new DateOnly(2027, 2, 20),
            Movement = movement,
            Details = details,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }
}
