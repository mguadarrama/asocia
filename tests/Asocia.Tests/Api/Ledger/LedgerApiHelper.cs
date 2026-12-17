using System.Net.Http.Json;
using System.Text.Json;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Ledger;

// Ayudas locales de los tests de la API del libro de caja. Se piden el CSRF y
// el JSON con el cliente autenticado, no con el anónimo de ApiFixture: el
// token antiforgery va ligado a la identidad y con la cabecera X-Test-Member
// cambia en cada petición.
internal static class LedgerApiHelper
{
    internal static async Task<string> GetCsrfAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString() ?? "";
    }

    internal static Task<HttpResponseMessage> GetAsync(HttpClient client, string url) =>
        SendAsync(client, HttpMethod.Get, url, body: null, csrf: null);

    internal static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Post, url, body, csrf);

    internal static Task<HttpResponseMessage> PutAsync(
        HttpClient client, string url, object? body, string? csrf) =>
        SendAsync(client, HttpMethod.Put, url, body, csrf);

    internal static Task<HttpResponseMessage> DeleteAsync(
        HttpClient client, string url, string? csrf) =>
        SendAsync(client, HttpMethod.Delete, url, body: null, csrf);

    internal static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? csrf)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrf is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrf);
        }

        return await client.SendAsync(request);
    }

    internal static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    // --- Datos inventados -------------------------------------------------

    internal static Task<Member> AddTreasurerAsync(ApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"tesorera-{Guid.NewGuid():N}@example.org", role: AppRole.Treasurer);

    internal static Task<Member> AddSecretaryAsync(ApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"secretaria-{Guid.NewGuid():N}@example.org", role: AppRole.Secretary);

    internal static Task<Member> AddTreasurerAsync(SharedApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"tesorera-{Guid.NewGuid():N}@example.org", role: AppRole.Treasurer);

    internal static Task<Member> AddSecretaryAsync(SharedApiFixture fixture) =>
        fixture.AddMemberAsync(
            email: $"secretaria-{Guid.NewGuid():N}@example.org", role: AppRole.Secretary);

    internal static async Task<CashAccount> SeedCashAccountAsync(
        ApiFixture fixture,
        string name = "Caja",
        decimal openingBalance = 100,
        DateOnly? openingDate = null,
        bool isActive = true)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = new CashAccount
        {
            Name = name,
            OpeningBalance = openingBalance,
            OpeningDate = openingDate ?? new DateOnly(2027, 1, 1),
            IsActive = isActive,
        };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    internal static async Task<LedgerCategory> SeedCategoryAsync(
        ApiFixture fixture,
        string name = "Gastos bancarios",
        LedgerCategoryKind kind = LedgerCategoryKind.Expense,
        bool isActive = true,
        int sortOrder = 10)
    {
        using var scope = fixture.Services.CreateScope();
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
        return category;
    }

    internal static async Task<CashEntry> SeedCashEntryAsync(
        ApiFixture fixture,
        int cashAccountId,
        decimal amount = 20,
        DateOnly? date = null,
        string description = "Compra de material",
        int? categoryId = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var entry = new CashEntry
        {
            CashAccountId = cashAccountId,
            Date = date ?? new DateOnly(2027, 2, 10),
            Description = description,
            Amount = amount,
            CategoryId = categoryId,
            CreatedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
        };
        db.CashEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry;
    }

    internal static async Task<BankTransaction> SeedTransactionAsync(
        ApiFixture fixture,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "REBUT",
        string details = "ASSEGURANCA LOCAL",
        int? categoryId = null,
        DateOnly? bookingDate = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = await db.BankAccounts.FirstOrDefaultAsync();
        if (account is null)
        {
            account = TestData.BankAccount(
                displayName: "Cuenta principal", iban: "ES0000000000000000000001");
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync();
        }

        var import = await db.BankStatementImports
            .FirstOrDefaultAsync(i => i.BankAccountId == account.Id);
        if (import is null)
        {
            import = new BankStatementImport
            {
                BankAccountId = account.Id,
                OriginalFileName = "moviments.xls",
                FileSha256 = Guid.NewGuid().ToString("N"),
                ImportedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();
        }

        var date = bookingDate ?? new DateOnly(2027, 2, 20);
        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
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
        return transaction;
    }

    internal static async Task<CategoryRule> SeedRuleAsync(
        ApiFixture fixture,
        int categoryId,
        string movementKey = "REBUT",
        string? detailsKey = "ASSEGURANCA LOCAL")
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var rule = new CategoryRule
        {
            CategoryId = categoryId,
            MovementKey = movementKey,
            DetailsKey = detailsKey,
            CreatedAtUtc = fixture.Time.GetUtcNow().UtcDateTime,
        };
        db.CategoryRules.Add(rule);
        await db.SaveChangesAsync();
        return rule;
    }

    // Socio con cuota mensual y sus meses generados, para cobrar en efectivo.
    internal static async Task<Member> SeedMonthlyMemberAsync(
        ApiFixture fixture,
        decimal amount = 30,
        DateOnly? joinedOn = null)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var feeType = TestData.FeeType(
            name: $"Cuota mensual {Guid.NewGuid():N}",
            kind: FeeKind.Periodic,
            period: FeePeriod.Monthly,
            defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 0;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = TestData.Member(
            firstName: "Marta",
            lastName: "Puig Soler",
            email: $"mensual-{Guid.NewGuid():N}@example.org",
            joinedOn: joinedOn ?? new DateOnly(2027, 1, 10),
            time: fixture.Time);
        member.RecurringFeeTypeId = feeType.Id;
        db.Members.Add(member);
        await db.SaveChangesAsync();

        var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
        await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        return member;
    }

    internal static async Task<CashEntry?> FindCashEntryAsync(ApiFixture fixture, int id)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CashEntries.FindAsync(id);
    }

    internal static async Task<LedgerCategory?> FindCategoryAsync(ApiFixture fixture, int id)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.LedgerCategories.FindAsync(id);
    }

    internal static async Task<CategoryRule?> FindRuleAsync(ApiFixture fixture, int id)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CategoryRules.FindAsync(id);
    }

    internal static async Task<BankTransaction?> FindTransactionAsync(ApiFixture fixture, int id)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.FindAsync(id);
    }

    internal static async Task<CashAccount?> FindCashAccountAsync(ApiFixture fixture, int id)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CashAccounts.FindAsync(id);
    }

    internal static async Task<List<CategoryRule>> LoadRulesAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CategoryRules
            .Include(r => r.Category)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    internal static string? Code(JsonDocument problem) =>
        problem.RootElement.GetProperty("code").GetString();
}
