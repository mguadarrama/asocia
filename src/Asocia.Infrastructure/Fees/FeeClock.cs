using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;

namespace Asocia.Infrastructure.Fees;

// «Hoy» para las cuotas: la fecha de la asociación (Ajustes → zona horaria),
// no la fecha UTC. Es la misma conversión que hace LocalTime en la web.
internal static class FeeClock
{
    public static async Task<DateOnly> TodayAsync(
        TimeProvider time, IAssociationSettingsProvider settings, CancellationToken ct)
    {
        var configuration = await settings.GetAsync(ct);
        var zone = AssociationTimeZone.Resolve(configuration.TimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(time.GetUtcNow().UtcDateTime, zone);
        return DateOnly.FromDateTime(local);
    }
}
