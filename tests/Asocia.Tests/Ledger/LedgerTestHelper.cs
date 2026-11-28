using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Datos inventados y ayudas para los tests del libro de caja. Propio de esta
// carpeta: tests/*/Support no se toca.
public static class LedgerTestHelper
{
    public static async Task<int> SeedCategoryAsync(
        IServiceProvider services,
        string name = "Gastos bancarios",
        LedgerCategoryKind kind = LedgerCategoryKind.Expense,
        bool isActive = true,
        int sortOrder = 10)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var category = new LedgerCategory
        {
            Name = name,
            Kind = kind,
            IsActive = isActive,
            SortOrder = sortOrder,
        };
        db.LedgerCategories.Add(category);
        await db.SaveChangesAsync();
        return category.Id;
    }

    public static async Task<int> SeedTransactionAsync(
        IServiceProvider services,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "REBUT",
        string details = "ASSEGURANCA LOCAL",
        int? categoryId = null,
        int? accountId = null,
        DateOnly? bookingDate = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = accountId ?? await db.BankAccounts.Select(a => (int?)a.Id).FirstOrDefaultAsync();
        if (account is null)
        {
            var created = TestData.BankAccount(iban: "ES0000000000000000000001");
            db.BankAccounts.Add(created);
            await db.SaveChangesAsync();
            account = created.Id;
        }

        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == account)
            .Select(i => (int?)i.Id)
            .FirstOrDefaultAsync();
        if (importId is null)
        {
            var import = new BankStatementImport
            {
                BankAccountId = account.Value,
                OriginalFileName = "moviments.xls",
                FileSha256 = Guid.NewGuid().ToString("N"),
                ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();
            importId = import.Id;
        }

        var date = bookingDate ?? new DateOnly(2027, 2, 20);
        var transaction = new BankTransaction
        {
            BankAccountId = account.Value,
            ImportId = importId.Value,
            BookingDate = date,
            ValueDate = date,
            Movement = movement,
            Details = details,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = status,
            CategoryId = categoryId,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    public static async Task<List<CategoryRule>> LoadRulesAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CategoryRules
            .Include(r => r.Category)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    public static async Task<BankTransaction> LoadTransactionAsync(
        IServiceProvider services, int transactionId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
    }

    public static async Task<LedgerCategory> LoadCategoryAsync(
        IServiceProvider services, int categoryId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.LedgerCategories.SingleAsync(c => c.Id == categoryId);
    }
}
