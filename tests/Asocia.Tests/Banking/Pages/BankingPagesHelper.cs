using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Ledger;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Pages;

// Datos inventados para la tabla de movimientos. Propio de esta carpeta:
// tests/*/Support no se toca.
internal static class BankingPagesHelper
{
    public static readonly DateTime Now = new(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

    public static async Task<int> SeedAccountAsync(
        IServiceProvider services,
        string displayName = "Cuenta principal",
        string iban = "ES0000000000000000000000")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount(displayName: displayName, iban: iban);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        db.BankStatementImports.Add(new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Now,
        });
        await db.SaveChangesAsync();
        return account.Id;
    }

    public static async Task<int> SeedTransactionAsync(
        IServiceProvider services,
        int accountId,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "REBUT",
        string details = "MOVIMENT EXEMPLE",
        DateOnly? bookingDate = null,
        DateOnly? valueDate = null,
        int? categoryId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var transaction = BuildTransaction(
            await ImportIdAsync(db, accountId),
            accountId,
            amount,
            status,
            movement,
            details,
            bookingDate ?? new DateOnly(2027, 3, 12),
            valueDate,
            categoryId);
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    public static async Task<int> SeedCategoryAsync(
        IServiceProvider services,
        string name = "Mantenimiento") =>
        await LedgerTestHelper.SeedCategoryAsync(services, name: name);

    // Un ingreso emparejado con un socio y los meses que cubre. El socio
    // puede tener alias y las cuotas mensuales se crean con su concepto
    // neutro («2027-03»), como las crea la app.
    public static async Task<MatchedSeed> SeedMatchedIncomeAsync(
        IServiceProvider services,
        int accountId,
        string firstName = "Sebastià",
        string lastName = "Puig Soler",
        string? alias = "Sebas",
        IReadOnlyList<DateOnly>? months = null,
        decimal amount = 120m,
        DateOnly? bookingDate = null,
        string movement = "TRANSFERÈNCIA",
        string details = "QUOTA")
    {
        months ??= [new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 1)];
        var date = bookingDate ?? new DateOnly(2027, 3, 12);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var member = TestData.Member(firstName: firstName, lastName: lastName);
        member.Alias = alias;
        db.Members.Add(member);

        var feeType = TestData.FeeType(
            name: "Cuota mensual", period: FeePeriod.Monthly, defaultAmount: 60m);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var perCharge = amount / months.Count;
        var charges = months
            .Select(month => new FeeCharge
            {
                MemberId = member.Id,
                FeeTypeId = feeType.Id,
                Concept = RecurringFeeCalendar.ToConcept(month),
                PeriodStart = month,
                PeriodEnd = month.AddMonths(1).AddDays(-1),
                Amount = perCharge,
                DueDate = month.AddDays(9),
                CreatedAtUtc = Now,
            })
            .ToList();
        db.FeeCharges.AddRange(charges);
        await db.SaveChangesAsync();

        var transaction = BuildTransaction(
            await ImportIdAsync(db, accountId),
            accountId,
            amount,
            BankTransactionStatus.Matched,
            movement,
            details,
            date,
            valueDate: null,
            categoryId: null);
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();

        foreach (var charge in charges)
        {
            db.FeePayments.Add(new FeePayment
            {
                FeeChargeId = charge.Id,
                Amount = charge.Amount,
                PaidOn = date,
                Method = PaymentMethod.BankTransfer,
                BankTransactionId = transaction.Id,
                RecordedAtUtc = Now,
            });
        }

        await db.SaveChangesAsync();
        return new MatchedSeed(transaction.Id, member.Id, charges.Select(c => c.Id).ToList());
    }

    // Muchos ingresos emparejados de golpe, para probar totales y numero de
    // consultas sin hacer una peticion por fila.
    public static async Task SeedMatchedBatchAsync(
        IServiceProvider services,
        int accountId,
        int count,
        decimal amount = 60m)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var member = TestData.Member(firstName: "Socia", lastName: "En Lot");
        member.Alias = "Lot";
        db.Members.Add(member);

        var feeType = TestData.FeeType(
            name: "Cuota mensual", period: FeePeriod.Monthly, defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var importId = await ImportIdAsync(db, accountId);
        var transactions = new List<BankTransaction>(count);
        var charges = new List<FeeCharge>(count);
        for (var i = 0; i < count; i++)
        {
            var month = new DateOnly(2026, 1, 1).AddMonths(i);
            charges.Add(new FeeCharge
            {
                MemberId = member.Id,
                FeeTypeId = feeType.Id,
                Concept = RecurringFeeCalendar.ToConcept(month),
                PeriodStart = month,
                PeriodEnd = month.AddMonths(1).AddDays(-1),
                Amount = amount,
                DueDate = month.AddDays(9),
                CreatedAtUtc = Now,
            });
            transactions.Add(BuildTransaction(
                importId,
                accountId,
                amount,
                BankTransactionStatus.Matched,
                "TRANSFERÈNCIA",
                $"QUOTA LOT {i:000}",
                month.AddDays(9),
                valueDate: null,
                categoryId: null));
        }

        db.FeeCharges.AddRange(charges);
        db.BankTransactions.AddRange(transactions);
        await db.SaveChangesAsync();

        for (var i = 0; i < count; i++)
        {
            db.FeePayments.Add(new FeePayment
            {
                FeeChargeId = charges[i].Id,
                Amount = amount,
                PaidOn = transactions[i].BookingDate,
                Method = PaymentMethod.BankTransfer,
                BankTransactionId = transactions[i].Id,
                RecordedAtUtc = Now,
            });
        }

        await db.SaveChangesAsync();
    }

    private static BankTransaction BuildTransaction(
        int importId,
        int accountId,
        decimal amount,
        BankTransactionStatus status,
        string movement,
        string details,
        DateOnly bookingDate,
        DateOnly? valueDate,
        int? categoryId) =>
        new()
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = bookingDate,
            ValueDate = valueDate ?? bookingDate,
            Movement = movement,
            Details = details,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = status,
            CategoryId = categoryId,
        };

    private static async Task<int> ImportIdAsync(AsociaDbContext db, int accountId) =>
        await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .SingleAsync();

    internal sealed record MatchedSeed(
        int TransactionId, int MemberId, IReadOnlyList<int> ChargeIds);
}
