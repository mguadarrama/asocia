using Asocia.Core.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Auth;

// Limpieza diaria: borra los tokens caducados hace mas de 7 dias.
public sealed class ExpiredTokenCleanupService(
    IServiceProvider services,
    ILogger<ExpiredTokenCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await PurgeOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PurgeOnceAsync(stoppingToken);
        }
    }

    private async Task PurgeOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = services.CreateScope();
            var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
            var removed = await magic.PurgeExpiredAsync(ct);
            if (removed > 0)
            {
                logger.LogInformation("Tokens de enlace magico borrados: {Count}.", removed);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "La limpieza de tokens caducados ha fallado; se reintentara manana.");
        }
    }
}
