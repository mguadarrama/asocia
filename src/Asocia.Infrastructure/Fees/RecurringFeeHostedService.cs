using Asocia.Core.Fees;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Asocia.Infrastructure.Fees;

// Genera los meses de cuota al arrancar y una vez al día. Usa un ámbito
// propio porque el DbContext es scoped y el hosted service es singleton.
public sealed class RecurringFeeHostedService(IServiceScopeFactory scopeFactory, TimeProvider time)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await EnsureAsync(stoppingToken);
        }
    }

    private async Task EnsureAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            await service.EnsureChargesAsync(today, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // La generación es oportunista: si la base de datos aún no está
            // lista al arrancar, ya se generará en la próxima pasada o al
            // abrir Revisar ingresos y «Quién debe qué».
        }
    }
}
