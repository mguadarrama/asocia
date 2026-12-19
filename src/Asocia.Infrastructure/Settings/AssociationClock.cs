using Asocia.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Settings;

// «Hoy» para toda la aplicación: la fecha en la zona horaria de la
// asociación (Ajustes → zona horaria), no la fecha UTC. A las 00:30 del
// 1 de julio en Madrid, UTC todavía dice 30 de junio.
//
// Lee los ajustes con el proveedor, que puede abrir su propio DbContext y,
// la primera vez, crear la fila. Por eso se llama antes de abrir una
// transacción de escritura, nunca dentro.
public static class AssociationClock
{
    public static async Task<DateOnly> TodayAsync(
        TimeProvider time, IAssociationSettingsProvider settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(settings);

        var configuration = await settings.GetAsync(ct);
        var zone = AssociationTimeZone.Resolve(configuration.TimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, zone);
        return DateOnly.FromDateTime(local);
    }

    // Inicio y fin del día actual en la zona de la asociación, en UTC. Si la
    // zona no se reconoce, se usa UTC y se avisa en el log (si lo hay).
    public static async Task<AssociationDayUtc> TodayRangeUtcAsync(
        TimeProvider time, IAssociationSettingsProvider settings, ILogger? log, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(settings);

        var configuration = await settings.GetAsync(ct);
        var zone = AssociationTimeZone.Resolve(configuration.TimeZoneId, log);
        var localNow = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var startLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, 0, 0, 0, DateTimeKind.Unspecified);
        return new AssociationDayUtc(
            TimeZoneInfo.ConvertTimeToUtc(startLocal, zone),
            TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(1), zone));
    }
}
