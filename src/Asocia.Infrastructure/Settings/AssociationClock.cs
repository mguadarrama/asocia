using Asocia.Core.Settings;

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
}
