using System.Diagnostics;
using Asocia.Core.Banking;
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
// 12 meses y hasta 1000 ingresos pendientes. El GET responde en menos de 5 s
// y no crea cargos (la unica escritura del GET es el EnsureCharges inicial).
//
// Lo que de verdad importa no es el tiempo (depende de la maquina y de si
// otros tests corren a la vez) sino que el numero de consultas SQL de la
// peticion no crezca con el numero de movimientos: se mide con 100 y con
// 1000 pendientes y la diferencia tiene que ser minima. Por eso el test va en
// su propia coleccion no paralela (ReconcilePerformanceCollection) y mide la
// segunda peticion, con la compilacion de Razor, el JIT y los planes de
// consulta ya hechos en el calentamiento.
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
    public async Task ReconcilePage_WithManyIncomes_StaysFast_AndQueriesDoNotGrow()
    {
        var counter = new CountingCommandInterceptor();

        // La factoria normal de los tests mas el contador de consultas, que
        // solo se registra en este test (AsociaWebFactory no lo conoce).
        using var baseFactory = new AsociaWebFactory(_data.Path);
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddDbContext<AsociaDbContext>((_, options) => options.AddInterceptors(counter))));
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services);
        await SeedMembersAsync(factory.Services, feeTypeId, MemberCount);
        var accountId = await SeedAccountAsync(factory.Services);
        await SeedTransactionsAsync(factory.Services, accountId, PendingSmall, start: 0);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(Today);
        }

        var url = $"/Banking/Reconcile?accountId={accountId}";

        // Calentamiento (compilacion Razor, JIT y planes de consulta), fuera
        // de la medicion. A partir de aqui el GET ya no crea cargos.
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, url);
        var chargesBefore = await CountChargesAsync(factory.Services);

        var small = await MeasureAsync(
            () => MembersTestHelper.GetStringAsync(client, treasurerId, url), counter);

        // El mismo dato con 900 pendientes mas: el escenario grande.
        await SeedTransactionsAsync(
            factory.Services, accountId, PendingBig - PendingSmall, start: PendingSmall);
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, url);

        var big = await MeasureAsync(
            () => MembersTestHelper.GetStringAsync(client, treasurerId, url), counter);

        var chargesAfter = await CountChargesAsync(factory.Services);

        output.WriteLine(
            $"{MemberCount} socios; {PendingSmall} pendientes: {small.Elapsed.TotalMilliseconds:0} ms y {small.Queries} consultas.");
        output.WriteLine(
            $"{MemberCount} socios; {PendingBig} pendientes: {big.Elapsed.TotalMilliseconds:0} ms y {big.Queries} consultas.");

        Assert.Equal(chargesBefore, chargesAfter);

        // Si el interceptor no estuviera registrado el conteo seria 0 y la
        // comparacion no probaria nada.
        Assert.True(small.Queries > 0, "El contador de consultas no ha visto ninguna consulta.");
        Assert.True(
            Math.Abs(big.Queries - small.Queries) < MaxExtraQueries,
            $"Las consultas crecen con los movimientos: {small.Queries} con {PendingSmall} y "
                + $"{big.Queries} con {PendingBig}.");
        Assert.True(
            big.Elapsed < MaxDuration,
            $"El GET con {PendingBig} pendientes tardo {big.Elapsed.TotalMilliseconds:0} ms.");
    }

    private static async Task<Measurement> MeasureAsync(
        Func<Task<string>> action, CountingCommandInterceptor counter)
    {
        counter.Reset();
        var watch = Stopwatch.StartNew();
        var html = await action();
        watch.Stop();
        var queries = counter.Count;
        Assert.Contains("movimientos pendientes", html, StringComparison.Ordinal);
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
