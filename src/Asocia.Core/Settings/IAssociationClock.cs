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
}
