using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Settings;

// Única implementación que convierte el identificador de zona horaria de
// AssociationSettings en un TimeZoneInfo. La usan las vistas (LocalTime) y la
// cola de emails (a través de IAssociationClock.TodayRangeUtcAsync), para que la zona sea la misma en toda la
// aplicación. En Windows los IDs IANA (Europe/Madrid) no existen: se
// convierten a ID de Windows. Si todo falla, UTC con aviso en el log.
public static class AssociationTimeZone
{
    public static TimeZoneInfo Resolve(string? timeZoneId, ILogger? log = null)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
            }

            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId)
                && windowsId is not null)
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                }
                catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
                {
                }
            }
        }

        log?.LogWarning(
            "Zona horaria desconocida ({TimeZoneId}); se usa UTC.",
            timeZoneId);
        return TimeZoneInfo.Utc;
    }
}
