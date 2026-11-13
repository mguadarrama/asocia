using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

// Las columnas que guardan el Id de otra entidad sin navegacion tambien
// tienen clave foranea con Restrict (migracion AddMissingForeignKeys).
public sealed class ForeignKeyConstraintTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task FeePayment_WithUnknownBankTransactionId_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var chargeId = await SeedChargeAsync(db, factory.Time);

        var payment = TestData.FeePayment(chargeId, 60, time: factory.Time);
        payment.BankTransactionId = 999999;
        db.FeePayments.Add(payment);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DeleteBankTransaction_WithPayments_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        int transactionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            transactionId = await SeedTransactionAsync(db, factory.Time);
            var chargeId = await SeedChargeAsync(db, factory.Time);
            var payment = TestData.FeePayment(chargeId, 60, time: factory.Time);
            payment.BankTransactionId = transactionId;
            db.FeePayments.Add(payment);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var transaction = await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
            db.BankTransactions.Remove(transaction);

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task FeePayment_WithUnknownRecordedByMemberId_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var chargeId = await SeedChargeAsync(db, factory.Time);

        var payment = TestData.FeePayment(chargeId, 60, time: factory.Time);
        payment.RecordedByMemberId = 999999;
        db.FeePayments.Add(payment);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Import_WithUnknownImportedByMemberId_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        db.BankStatementImports.Add(NewImport(account.Id, factory.Time, importedByMemberId: 999999));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Transaction_WithUnknownReviewedByMemberId_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await SeedImportAsync(db, factory.Time);

        var accountId = await db.BankStatementImports
            .Where(i => i.Id == importId)
            .Select(i => i.BankAccountId)
            .SingleAsync();
        db.BankTransactions.Add(NewTransaction(accountId, importId, reviewedByMemberId: 999999));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task HistoryEntry_WithUnknownByMemberId_ThrowsDbUpdateException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(time: factory.Time);
        db.Members.Add(member);
        await db.SaveChangesAsync();

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = factory.Time.GetUtcNow().UtcDateTime,
            Kind = MemberHistoryKind.DataChanged,
            ByMemberId = 999999,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Links_WithKnownIds_SaveWithoutErrors()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(time: factory.Time);
        db.Members.Add(member);
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = NewImport(account.Id, factory.Time, importedByMemberId: member.Id);
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        db.BankTransactions.Add(NewTransaction(account.Id, import.Id, reviewedByMemberId: member.Id));
        await db.SaveChangesAsync();
        var transactionId = await db.BankTransactions.Select(t => t.Id).SingleAsync();

        var feeType = TestData.FeeType();
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        var charge = TestData.FeeCharge(member.Id, feeType.Id, time: factory.Time);
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();

        var payment = TestData.FeePayment(charge.Id, 60, time: factory.Time);
        payment.BankTransactionId = transactionId;
        payment.RecordedByMemberId = member.Id;
        db.FeePayments.Add(payment);
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = factory.Time.GetUtcNow().UtcDateTime,
            Kind = MemberHistoryKind.DataChanged,
            ByMemberId = member.Id,
        });

        var saved = await db.SaveChangesAsync();
        Assert.Equal(2, saved);
    }

    private static async Task<int> SeedChargeAsync(AsociaDbContext db, FakeTimeProvider time)
    {
        var member = TestData.Member(time: time);
        db.Members.Add(member);
        var feeType = TestData.FeeType();
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var charge = TestData.FeeCharge(member.Id, feeType.Id, time: time);
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();

        return charge.Id;
    }

    private static async Task<int> SeedImportAsync(AsociaDbContext db, FakeTimeProvider time)
    {
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = NewImport(account.Id, time, importedByMemberId: null);
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        return import.Id;
    }

    private static async Task<int> SeedTransactionAsync(AsociaDbContext db, FakeTimeProvider time)
    {
        var importId = await SeedImportAsync(db, time);
        var accountId = await db.BankStatementImports
            .Where(i => i.Id == importId)
            .Select(i => i.BankAccountId)
            .SingleAsync();

        db.BankTransactions.Add(NewTransaction(accountId, importId, reviewedByMemberId: null));
        await db.SaveChangesAsync();

        return await db.BankTransactions.Select(t => t.Id).SingleAsync();
    }

    private static BankStatementImport NewImport(int accountId, FakeTimeProvider time, int? importedByMemberId) =>
        new()
        {
            BankAccountId = accountId,
            OriginalFileName = "extracto.xls",
            FileSha256 = new string('a', 64),
            ImportedAtUtc = time.GetUtcNow().UtcDateTime,
            ImportedByMemberId = importedByMemberId,
        };

    private static BankTransaction NewTransaction(int accountId, int importId, int? reviewedByMemberId) =>
        new()
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = new DateOnly(2027, 2, 15),
            ValueDate = new DateOnly(2027, 2, 15),
            Movement = "TRANSF A FAVOR",
            Details = "Cuota anual",
            Amount = 60,
            Fingerprint = new string('b', 64),
            Status = BankTransactionStatus.Unreviewed,
            ReviewedByMemberId = reviewedByMemberId,
        };
}
