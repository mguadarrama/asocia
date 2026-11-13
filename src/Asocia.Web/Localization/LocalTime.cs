using Asocia.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Localization;

// Convierte instantes UTC a la hora de la asociación para mostrarlos.
// La zona sale de Asocia:TimeZone (Europe/Madrid por defecto); si no es
// válida se registra un error y se usa UTC. Las fechas DateOnly no cambian.
public sealed class LocalTime(IOptionsMonitor<AsociaOptions> options, ILogger<LocalTime> logger)
{
    public TimeZoneInfo TimeZone
    {
        get
        {
            var id = options.CurrentValue.TimeZone;
            if (string.IsNullOrWhiteSpace(id))
            {
                return TimeZoneInfo.Utc;
            }

            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                logger.LogError(ex, "Zona horaria no válida: {TimeZoneId}. Se usa UTC.", id);
                return TimeZoneInfo.Utc;
            }
        }
    }

    public DateTime ToLocal(DateTime utc)
    {
        var instant = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(instant, TimeZone);
    }
}
