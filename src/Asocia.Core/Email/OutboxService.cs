using Asocia.Core.Common;

namespace Asocia.Core.Email;

// Estado de la cola de emails y reintento de los fallidos. Las estadísticas
// las calcula OutboxProcessor (mismo «hoy» y mismo límite que el envío) y la
// lista de fallidos es una lectura de IOutboxQueryService.
public sealed class OutboxService(
    IEmailOutboxRepository outbox,
    IOutboxQueryService queries,
    OutboxProcessor processor,
    IUnitOfWork unitOfWork,
    IOutboxNotifier notifier,
    TimeProvider time) : IOutboxService
{
    public Task<OutboxStats> GetStatsAsync(CancellationToken ct = default) =>
        processor.GetStatsAsync(ct);

    public Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(
        int take = 100, CancellationToken ct = default) =>
        queries.ListFailedAsync(take <= 0 ? 100 : Math.Min(take, 1000), ct);

    public async Task<int> RetryFailedAsync(CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var failed = await outbox.ListFailedAsync(ct);
        foreach (var message in failed)
        {
            message.Status = OutboxStatus.Pending;
            message.Attempts = 0;
            message.NotBeforeUtc = now;
            message.LastError = null;
        }

        await unitOfWork.SaveChangesAsync(ct);
        if (failed.Count > 0)
        {
            notifier.Notify();
        }

        return failed.Count;
    }
}
