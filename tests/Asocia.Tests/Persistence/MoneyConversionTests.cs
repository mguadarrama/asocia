using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

public sealed class MoneyConversionTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Decimal_Saved_AsCentsInteger_AndReadBack()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.FeeTypes.Add(TestData.FeeType(defaultAmount: 12.34m));

            var account = TestData.BankAccount();
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync();

            var import = new BankStatementImport
            {
                BankAccountId = account.Id,
                OriginalFileName = "extracto.xls",
                FileSha256 = new string('a', 64),
                ImportedAtUtc = new DateTime(2027, 4, 2, 12, 0, 0, DateTimeKind.Utc),
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();

            db.BankTransactions.Add(new BankTransaction
            {
                BankAccountId = account.Id,
                ImportId = import.Id,
                BookingDate = new DateOnly(2027, 3, 31),
                ValueDate = new DateOnly(2027, 3, 31),
                Movement = "TRANSF A FAVOR NOSTRE",
                Details = "Quota socia",
                Amount = 60,
                Balance = 10.05m,
                Fingerprint = new string('b', 64),
            });
            await db.SaveChangesAsync();
        }

        var dbFile = Path.Combine(_data.Path, "app.db");
        Assert.Equal(1234L, await RawAsync(dbFile, "SELECT DefaultAmount FROM FeeTypes;"));
        Assert.Equal(6000L, await RawAsync(dbFile, "SELECT Amount FROM BankTransactions;"));
        Assert.Equal(1005L, await RawAsync(dbFile, "SELECT Balance FROM BankTransactions;"));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var feeType = await db.FeeTypes.AsNoTracking().SingleAsync();
            Assert.Equal(12.34m, feeType.DefaultAmount);

            var transaction = await db.BankTransactions.AsNoTracking().SingleAsync();
            Assert.Equal(60m, transaction.Amount);
            Assert.Equal(10.05m, transaction.Balance);
        }
    }

    [Fact]
    public async Task Sum_TranslatesToSql()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        int chargeId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = TestData.Member();
            var feeType = TestData.FeeType();
            db.Members.Add(member);
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();

            var charge = TestData.FeeCharge(member.Id, feeType.Id);
            db.FeeCharges.Add(charge);
            await db.SaveChangesAsync();
            chargeId = charge.Id;

            db.FeePayments.Add(TestData.FeePayment(chargeId, 12.34m));
            db.FeePayments.Add(TestData.FeePayment(chargeId, 0.66m));
            db.FeePayments.Add(TestData.FeePayment(chargeId, 100m));
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var total = await db.FeePayments.Where(p => p.FeeChargeId == chargeId).SumAsync(p => p.Amount);
            Assert.Equal(113.00m, total);
        }
    }

    private static async Task<object?> RawAsync(string dbFile, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={dbFile}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }
}
