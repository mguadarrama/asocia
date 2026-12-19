namespace Asocia.Core.Settings;

// Puerto de salida del «hoy» de la asociación: la fecha en su zona horaria
// (Ajustes → zona horaria), no la fecha UTC. Lo implementa
// SettingsAssociationClock con AssociationClock.
//
// Lee los ajustes con IAssociationSettingsProvider, que abre su propio
// DbContext y puede crear la fila la primera vez: los casos de uso lo piden
// siempre antes de IUnitOfWork.BeginTransactionAsync, nunca dentro.
public interface IAssociationClock
{
    Task<DateOnly> TodayAsync(CancellationToken ct = default);

    // El día de hoy en la zona horaria de la asociación, con su inicio y su
    // fin expresados en UTC (para filtrar instantes guardados en UTC, como
    // los envíos de hoy de la cola de emails).
    Task<AssociationDayUtc> TodayRangeUtcAsync(CancellationToken ct = default);
}

// Un día de la asociación en UTC: [StartUtc, EndUtc).
public sealed record AssociationDayUtc(DateTime StartUtc, DateTime EndUtc);
