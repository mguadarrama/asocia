using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;
using Microsoft.Extensions.Logging;

namespace Asocia.Web.Localization;

// Convierte instantes UTC a la hora de la asociación para mostrarlos.
// La zona sale de AssociationSettings.TimeZoneId (Ajustes → Asociación), que
// es la misma que usa la cola de emails para el límite diario. Scoped: la
// zona se resuelve una vez por petición, así que un cambio en Ajustes se ve
// en la petición siguiente y no se consulta por cada fecha mostrada. Si el
// identificador no es válido se registra un aviso y se usa UTC. Las fechas
// DateOnly no cambian.
public sealed class LocalTime(IAssociationSettingsProvider settings, ILogger<LocalTime> logger)
{
    private TimeZoneInfo? _timeZone;

    public TimeZoneInfo TimeZone => _timeZone ??= Resolve();

    public DateTime ToLocal(DateTime utc)
    {
        var instant = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(instant, TimeZone);
    }

    // Las vistas piden la zona de forma síncrona y el proveedor guarda la
    // fila en caché: como mucho hay una consulta por petición (y ninguna
    // mientras la caché siga válida).
    private TimeZoneInfo Resolve()
    {
        var id = settings.GetAsync().ConfigureAwait(false).GetAwaiter().GetResult().TimeZoneId;
        return AssociationTimeZone.Resolve(id, logger);
    }
}
