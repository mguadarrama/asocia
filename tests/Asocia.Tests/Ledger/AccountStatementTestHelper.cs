using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Datos inventados para el informe de estado de cuentas. Propio de esta
// carpeta: tests/*/Support no se toca.
public static class AccountStatementTestHelper
{
    public static async Task<int> SeedBankAccountAsync(
        IServiceProvider services,
        string name = "Cuenta principal",
        string iban = "ES0000000000000000000099")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount(displayName: name, iban: iban);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    public static async Task<int> SeedTransactionAsync(
        IServiceProvider services,
        int accountId,
        DateOnly date,
        decimal amount,
        decimal? balance,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "REBUT",
        string details = "CONCEPTE INVENTAT",
        int? categoryId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => (int?)i.Id)
            .FirstOrDefaultAsync();
        if (importId is null)
        {
            var import = new BankStatementImport
            {
                BankAccountId = accountId,
                OriginalFileName = "moviments-inventats.xls",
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
            ImportId = importId.Value,
            BookingDate = date,
            ValueDate = date,
            Movement = movement,
            Details = details,
            Amount = amount,
            Balance = balance,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = status,
            CategoryId = categoryId,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    public static async Task<int> SeedCashEntryAsync(
        IServiceProvider services,
        int cashAccountId,
        DateOnly date,
        string description,
        decimal amount,
        int? categoryId = null,
        int? feePaymentId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var entry = new CashEntry
        {
            CashAccountId = cashAccountId,
            Date = date,
            Description = description,
            Amount = amount,
            CategoryId = categoryId,
            FeePaymentId = feePaymentId,
            CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.CashEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    // Deuda de cuota del mes de paidOn y su pago. El pago puede ir enlazado
    // a un movimiento del banco (para marcarlo Matched) o ser un cobro de
    // caja (lo enlaza quien llama creando el apunte).
    public static async Task<int> SeedFeePaymentAsync(
        IServiceProvider services,
        int memberId,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method = PaymentMethod.BankTransfer,
        int? bankTransactionId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Name == "Cuota mensual informe");
        if (feeType is null)
        {
            feeType = TestData.FeeType(
                name: "Cuota mensual informe",
                kind: FeeKind.Periodic,
                period: FeePeriod.Monthly,
                defaultAmount: amount);
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();
        }

        var month = new DateOnly(paidOn.Year, paidOn.Month, 1);
        var charge = await db.FeeCharges
            .FirstOrDefaultAsync(c => c.MemberId == memberId && c.PeriodStart == month);
        if (charge is null)
        {
            charge = TestData.FeeCharge(
                memberId,
                feeType.Id,
                amount,
                periodStart: month,
                dueDate: month.AddDays(9));
            charge.PeriodEnd = month.AddMonths(1).AddDays(-1);
            charge.Concept = month.ToString("yyyy-MM");
            db.FeeCharges.Add(charge);
            await db.SaveChangesAsync();
        }

        var payment = new FeePayment
        {
            FeeChargeId = charge.Id,
            Amount = amount,
            PaidOn = paidOn,
            Method = method,
            BankTransactionId = bankTransactionId,
            RecordedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();
        return payment.Id;
    }
}
