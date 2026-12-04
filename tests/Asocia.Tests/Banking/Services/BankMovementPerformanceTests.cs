using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Reconciliation;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Asocia.Tests.Banking.Services;

// La tabla de movimientos hace un número fijo de consultas: 10 y 100 filas
// tienen que costar prácticamente lo mismo (no una consulta por fila).
public sealed class BankMovementPerformanceTests(ITestOutputHelper output) : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task ListAsync_QueriesDoNotGrowWithRows()
    {
        var counter = new CountingCommandInterceptor();

        using var baseFactory = new AsociaWebFactory(_data.Path);
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddDbContext<AsociaDbContext>((_, options) => options.AddInterceptors(counter))));
        _ = factory.CreateClient();

        var smallAccount = await BankingPagesHelper.SeedAccountAsync(
            factory.Services, "Cuenta pequeña", "ES0000000000000000000001");
        var bigAccount = await BankingPagesHelper.SeedAccountAsync(
            factory.Services, "Cuenta grande", "ES0000000000000000000002");
        await BankingPagesHelper.SeedMatchedBatchAsync(factory.Services, smallAccount, 10);
        await BankingPagesHelper.SeedMatchedBatchAsync(factory.Services, bigAccount, 100);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBankMovementService>();

        // Calentamiento: JIT y planes de consulta.
        _ = await service.ListAsync(new BankMovementQuery(AccountId: smallAccount));
        _ = await service.ListAsync(new BankMovementQuery(AccountId: bigAccount));

        counter.Reset();
        var small = await service.ListAsync(new BankMovementQuery(AccountId: smallAccount));
        var smallQueries = counter.Count;

        counter.Reset();
        var big = await service.ListAsync(new BankMovementQuery(AccountId: bigAccount));
        var bigQueries = counter.Count;

        output.WriteLine(
            $"{small.TotalCount} filas: {smallQueries} consultas; "
                + $"{big.TotalCount} filas: {bigQueries} consultas.");

        Assert.Equal(10, small.TotalCount);
        Assert.Equal(100, big.TotalCount);
        Assert.True(smallQueries > 0, "El contador de consultas no ha visto ninguna consulta.");
        Assert.True(
            Math.Abs(bigQueries - smallQueries) <= 2,
            $"Las consultas crecen con las filas: {smallQueries} con 10 y {bigQueries} con 100.");
    }
}
