using Asocia.Core.Settings;

namespace Asocia.Infrastructure.Settings;

// IAssociationClock sobre AssociationClock: la fecha de hoy en la zona
// horaria de los ajustes.
public sealed class SettingsAssociationClock(
    TimeProvider time, IAssociationSettingsProvider settings) : IAssociationClock
{
    public Task<DateOnly> TodayAsync(CancellationToken ct = default) =>
        AssociationClock.TodayAsync(time, settings, ct);
}
