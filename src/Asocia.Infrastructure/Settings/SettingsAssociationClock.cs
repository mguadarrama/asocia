using Asocia.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Settings;

// IAssociationClock sobre AssociationClock: la fecha de hoy en la zona
// horaria de los ajustes. El log (opcional) avisa si la zona no se reconoce
// al calcular el día en UTC, como hacía la cola de emails.
public sealed class SettingsAssociationClock(
    TimeProvider time,
    IAssociationSettingsProvider settings,
    ILogger<SettingsAssociationClock>? logger = null) : IAssociationClock
{
    public Task<DateOnly> TodayAsync(CancellationToken ct = default) =>
        AssociationClock.TodayAsync(time, settings, ct);

    public Task<AssociationDayUtc> TodayRangeUtcAsync(CancellationToken ct = default) =>
        AssociationClock.TodayRangeUtcAsync(time, settings, logger, ct);
}
