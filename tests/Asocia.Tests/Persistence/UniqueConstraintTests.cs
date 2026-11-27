using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

public sealed class UniqueConstraintTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task DuplicateEmail_WithDifferentCaseOrSpaces_Fails()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.Members.Add(TestData.Member(email: "Socia@Example.org "));
        await db.SaveChangesAsync();

        db.Members.Add(TestData.Member(email: "socia@example.org"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicateMemberNumber_Fails()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var first = TestData.Member();
        var second = TestData.Member();
        second.MemberNumber = first.MemberNumber;
        db.Members.Add(first);
        await db.SaveChangesAsync();

        db.Members.Add(second);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicatePeriodicFeeCharge_Fails_ButExtraordinaryWithoutPeriod_AllowsRepeats()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        var feeType = TestData.FeeType();
        db.Members.Add(member);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        db.FeeCharges.Add(TestData.FeeCharge(member.Id, feeType.Id));
        await db.SaveChangesAsync();

        db.FeeCharges.Add(TestData.FeeCharge(member.Id, feeType.Id));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        // La entidad fallida sigue en el tracker: hay que soltarla para seguir.
        foreach (var entry in db.ChangeTracker.Entries<FeeCharge>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }

        var extraordinary = TestData.FeeType("Derrama local", FeeKind.Extraordinary, FeePeriod.None);
        db.FeeTypes.Add(extraordinary);
        await db.SaveChangesAsync();

        var first = TestData.FeeCharge(member.Id, extraordinary.Id);
        first.PeriodStart = null;
        first.PeriodEnd = null;
        var second = TestData.FeeCharge(member.Id, extraordinary.Id);
        second.PeriodStart = null;
        second.PeriodEnd = null;
        db.FeeCharges.Add(first);
        db.FeeCharges.Add(second);
        await db.SaveChangesAsync();
    }

    // Una sola cuota mensual recurrente por socio y mes, aunque sea de otro
    // tipo: el índice filtrado no deja crear la segunda.
    [Fact]
    public async Task DuplicateRecurringMonth_WithAnotherFeeType_Fails()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        var firstType = TestData.FeeType(
            "Cuota mensual A", FeeKind.Periodic, FeePeriod.Monthly, 150);
        var secondType = TestData.FeeType(
            "Cuota mensual B", FeeKind.Periodic, FeePeriod.Monthly, 180);
        db.Members.Add(member);
        db.FeeTypes.AddRange(firstType, secondType);
        await db.SaveChangesAsync();

        var january = new DateOnly(2027, 1, 1);
        var first = TestData.FeeCharge(member.Id, firstType.Id, amount: 150, periodStart: january);
        first.IsRecurring = true;
        db.FeeCharges.Add(first);
        await db.SaveChangesAsync();

        var second = TestData.FeeCharge(member.Id, secondType.Id, amount: 180, periodStart: january);
        second.IsRecurring = true;
        db.FeeCharges.Add(second);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicateFingerprint_InSameAccount_Fails_ButAllowsAcrossAccounts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var first = TestData.BankAccount(iban: "ES0000000000000000000001");
        var second = TestData.BankAccount(displayName: "Cuenta segunda", iban: "ES0000000000000000000002");
        db.BankAccounts.Add(first);
        db.BankAccounts.Add(second);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = first.Id,
            OriginalFileName = "extracto.xls",
            FileSha256 = new string('a', 64),
            ImportedAtUtc = new DateTime(2027, 4, 2, 12, 0, 0, DateTimeKind.Utc),
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        db.BankTransactions.Add(Transaction(first.Id, import.Id, new string('b', 64)));
        await db.SaveChangesAsync();

        db.BankTransactions.Add(Transaction(first.Id, import.Id, new string('b', 64)));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        // La entidad fallida sigue en el tracker: hay que soltarla para seguir.
        foreach (var entry in db.ChangeTracker.Entries<BankTransaction>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }

        db.BankTransactions.Add(Transaction(second.Id, import.Id, new string('b', 64)));
        await db.SaveChangesAsync();
    }

    private static BankTransaction Transaction(int accountId, int importId, string fingerprint) =>
        new()
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = new DateOnly(2027, 3, 31),
            ValueDate = new DateOnly(2027, 3, 31),
            Movement = "TRANSF A FAVOR NOSTRE",
            Details = "Quota socia",
            Amount = 60,
            Fingerprint = fingerprint,
        };
}
