using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Fees;

// Genera los meses de cuota al arrancar y una vez al día. Usa un ámbito
// propio porque el DbContext es scoped y el hosted service es singleton.
// «Hoy» es la fecha de la asociación (AssociationSettings.TimeZoneId), no la
// UTC: a las 22:30 UTC del 30 de junio en Madrid ya es 1 de julio.
public sealed class RecurringFeeHostedService(
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    ILogger<RecurringFeeHostedService> log)
    : BackgroundService
{
    // Mismo valor por defecto que DbAssociationSettingsProvider cuando la
    // fila aún no existe. Al arrancar se lee sin crearla: el hosted service
    // no debe competir con la primera escritura de los ajustes.
    private const string DefaultTimeZoneId = "Europe/Madrid";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await EnsureAsync(stoppingToken);
        }
    }

    // Una pasada, separada de ExecuteAsync para poder probarla sin esperar
    // al temporizador.
    public async Task RunOnceAsync(CancellationToken ct) => await EnsureAsync(ct);

    private async Task EnsureAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var today = await LocalTodayAsync(scope.ServiceProvider, ct);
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

    private async Task<DateOnly> LocalTodayAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AsociaDbContext>();
        var timeZoneId = await db.AssociationSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.TimeZoneId)
            .FirstOrDefaultAsync(ct) ?? DefaultTimeZoneId;
        var zone = AssociationTimeZone.Resolve(timeZoneId, log);
        var utc = DateTime.SpecifyKind(time.GetUtcNow().UtcDateTime, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
    }
}
