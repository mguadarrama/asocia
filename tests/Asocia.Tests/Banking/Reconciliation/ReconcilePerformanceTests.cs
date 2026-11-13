using System.Diagnostics;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Asocia.Tests.Banking.Reconciliation;

// Rendimiento de Revisar ingresos: 500 socios con cuota mensual desde hace
// 12 meses y 1000 ingresos pendientes. El GET responde en menos de 3 s y
// no crea cargos (la única escritura del GET es el EnsureCharges inicial).
public sealed class ReconcilePerformanceTests(ITestOutputHelper output) : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task ReconcilePage_With500MembersAnd1000Incomes_RespondsFast_AndCreatesNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services);
        await SeedMembersAsync(factory.Services, feeTypeId, 500);
        var accountId = await SeedAccountAsync(factory.Services);
        await SeedTransactionsAsync(factory.Services, accountId, 1000);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        // Calentamiento (compilación Razor y planes de consulta), fuera de
        // la medición. Ya no debe crear nada.
        _ = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");

        var before = await CountChargesAsync(factory.Services);

        var elapsed = await MeasureAsync(() => MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}"));

        var after = await CountChargesAsync(factory.Services);

        output.WriteLine($"GET Revisar ingresos (500 socios, 1000 pendientes): {elapsed.TotalMilliseconds:0} ms.");
        Assert.Equal(before, after);
        Assert.True(elapsed < TimeSpan.FromSeconds(3), $"El GET tardó {elapsed.TotalMilliseconds:0} ms.");
    }

    private static async Task<TimeSpan> MeasureAsync(Func<Task<string>> action)
    {
        var watch = Stopwatch.StartNew();
        var html = await action();
        watch.Stop();
        Assert.Contains("movimientos pendientes", html, StringComparison.Ordinal);
        return watch.Elapsed;
    }

    private static async Task<int> SeedMonthlyTypeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: 60);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 5;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task SeedMembersAsync(IServiceProvider services, int feeTypeId, int count)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);
        var members = new List<Member>();
        for (var i = 0; i < count; i++)
        {
            members.Add(new Member
            {
                MemberNumber = 100 + i,
                FirstName = $"Soci{i}",
                LastName = $"Exemple Cognom{i % 50}",
                Email = $"rendiment{i}@example.org",
                JoinedOn = new DateOnly(2026, 4, 1),
                RecurringFeeTypeId = feeTypeId,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
        }

        db.Members.AddRange(members);
        await db.SaveChangesAsync();
    }

    private static async Task<int> SeedAccountAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private static async Task SeedTransactionsAsync(IServiceProvider services, int accountId, int count)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .SingleAsync();

        var transactions = new List<BankTransaction>();
        for (var i = 0; i < count; i++)
        {
            var day = 1 + (i % 28);
            transactions.Add(new BankTransaction
            {
                BankAccountId = accountId,
                ImportId = importId,
                BookingDate = new DateOnly(2027, 1 + (i % 3), day),
                ValueDate = new DateOnly(2027, 1 + (i % 3), day),
                Movement = "TRANSF AL SEU FAVOR",
                Details = i % 2 == 0 ? $"QUOTA SOCI {100 + (i % 500)}" : $"SOCI{i % 500} EXEMPLE COGNOM{i % 50}",
                Amount = 60,
                Fingerprint = Guid.NewGuid().ToString("N"),
                Status = BankTransactionStatus.Unreviewed,
            });
        }

        db.BankTransactions.AddRange(transactions);
        await db.SaveChangesAsync();
    }

    private static async Task<int> CountChargesAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges.CountAsync();
    }
}
