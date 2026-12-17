using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;

namespace Asocia.Infrastructure.Fees;

// «Hoy» para las cuotas: la fecha de la asociación. Es el reloj común de
// AssociationClock, con el nombre que ya usan Cuotas y Caja.
internal static class FeeClock
{
    public static Task<DateOnly> TodayAsync(
        TimeProvider time, IAssociationSettingsProvider settings, CancellationToken ct) =>
        AssociationClock.TodayAsync(time, settings, ct);
}
