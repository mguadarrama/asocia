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
