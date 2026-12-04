using System.Diagnostics;
using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Asocia.Tests.Banking.Reconciliation;

// Rendimiento de Revisar ingresos: 500 socios con cuota mensual desde hace
// 12 meses y hasta 1000 ingresos pendientes. Lo que importa es que el número
// de consultas no crezca con las filas: se mide con 100 y con 1000 y la
// diferencia tiene que ser mínima. La colección no paralela evita competir con
// otros tests.
[Collection(ReconcilePerformanceCollection.Name)]
public sealed class ReconcilePerformanceTests(ITestOutputHelper output) : IDisposable
{
    private const int MemberCount = 500;
    private const int PendingSmall = 100;
    private const int PendingBig = 1000;
    private const int MaxExtraQueries = 5;
    private static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(5);
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task LoadAsync_WithManyIncomes_StaysFast_AndQueriesDoNotGrow()
    {
        var counter = new CountingCommandInterceptor();

        using var baseFactory = new AsociaWebFactory(_data.Path);
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddDbContext<AsociaDbContext>((_, options) => options.AddInterceptors(counter))));
        _ = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services);
        await SeedMembersAsync(factory.Services, feeTypeId, MemberCount);
        var accountId = await SeedAccountAsync(factory.Services);
        await SeedTransactionsAsync(factory.Services, accountId, PendingSmall, start: 0);

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IRecurringFeeService>()
                .EnsureChargesAsync(Today);
        }

        using var reviewScope = factory.Services.CreateScope();
        var review = reviewScope.ServiceProvider.GetRequiredService<IReconciliationReviewService>();

        // Calentamiento: JIT y planes de consulta, fuera de la medición.
        _ = await review.LoadAsync(accountId, 1);
        var chargesBefore = await CountChargesAsync(factory.Services);

        var small = await MeasureAsync(
            () => review.LoadAsync(accountId, 1), counter, PendingSmall);

        // El mismo dato con 900 pendientes más: el escenario grande.
        await SeedTransactionsAsync(
            factory.Services, accountId, PendingBig - PendingSmall, start: PendingSmall);
        _ = await review.LoadAsync(accountId, 1);

        var big = await MeasureAsync(
            () => review.LoadAsync(accountId, 1), counter, PendingBig);

        var chargesAfter = await CountChargesAsync(factory.Services);

        output.WriteLine(
            $"{MemberCount} socios; {PendingSmall} pendientes: "
                + $"{small.Elapsed.TotalMilliseconds:0} ms y {small.Queries} consultas.");
        output.WriteLine(
            $"{MemberCount} socios; {PendingBig} pendientes: "
                + $"{big.Elapsed.TotalMilliseconds:0} ms y {big.Queries} consultas.");

        Assert.Equal(chargesBefore, chargesAfter);
        Assert.True(small.Queries > 0, "El contador de consultas no ha visto ninguna consulta.");
        Assert.True(
            Math.Abs(big.Queries - small.Queries) < MaxExtraQueries,
            $"Las consultas crecen con los movimientos: {small.Queries} con {PendingSmall} y "
                + $"{big.Queries} con {PendingBig}.");
        Assert.True(
            big.Elapsed < MaxDuration,
            $"LoadAsync con {PendingBig} pendientes tardó {big.Elapsed.TotalMilliseconds:0} ms.");
    }

    private static async Task<Measurement> MeasureAsync(
        Func<Task<ReconcileList?>> action,
        CountingCommandInterceptor counter,
        int expectedPending)
    {
        counter.Reset();
        var watch = Stopwatch.StartNew();
        var page = await action();
        watch.Stop();
        var queries = counter.Count;

        Assert.NotNull(page);
        Assert.Equal(expectedPending, page.TotalPending);
        return new Measurement(watch.Elapsed, queries);
    }

    private readonly record struct Measurement(TimeSpan Elapsed, int Queries);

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

    private static async Task SeedTransactionsAsync(
        IServiceProvider services, int accountId, int count, int start)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .SingleAsync();

        var transactions = new List<BankTransaction>();
        for (var i = start; i < start + count; i++)
        {
            var day = 1 + (i % 28);
            transactions.Add(new BankTransaction
            {
                BankAccountId = accountId,
                ImportId = importId,
                BookingDate = new DateOnly(2027, 1 + (i % 3), day),
                ValueDate = new DateOnly(2027, 1 + (i % 3), day),
                Movement = "TRANSF AL SEU FAVOR",
                Details = i % 2 == 0
                    ? $"QUOTA SOCI {100 + (i % 500)}"
                    : $"SOCI{i % 500} EXEMPLE COGNOM{i % 50}",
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
