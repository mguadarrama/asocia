namespace Asocia.Core.Email;

// Lecturas y acciones de la pantalla de estado de la cola (Emails). Solo
// muestra destinatario y asunto: nunca el cuerpo.
public interface IOutboxService
{
    // Pendientes, enviados hoy, fallidos y límite diario.
    Task<OutboxStats> GetStatsAsync(CancellationToken ct = default);

    // Fallidos, del más reciente al más antiguo, como mucho take filas.
    Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(
        int take = 100, CancellationToken ct = default);

    // Devuelve los fallidos a Pending, sin intentos, listos para reintentar
    // ya, y avisa al despachador. Devuelve cuántos ha devuelto.
    Task<int> RetryFailedAsync(CancellationToken ct = default);
}
