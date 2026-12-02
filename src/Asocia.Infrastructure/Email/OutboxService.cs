using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Email;

// Estado de la cola de emails y reintento de los fallidos. La página deja de
// usar AsociaDbContext; las estadísticas siguen calculándose en
// OutboxProcessor para no duplicar los límites del día.
public sealed class OutboxService(
    AsociaDbContext db,
    OutboxProcessor processor,
    OutboxSignal signal,
    TimeProvider time) : IOutboxService
{
    public Task<OutboxStats> GetStatsAsync(CancellationToken ct = default) =>
        processor.GetStatsAsync(ct);

    public async Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(
        int take = 100, CancellationToken ct = default)
    {
        var limit = take <= 0 ? 100 : Math.Min(take, 1000);
        return await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.Status == OutboxStatus.Failed)
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(limit)
            .Select(m => new FailedOutboxMessage(
                m.Id, m.ToAddress, m.Subject, m.Attempts, m.LastError, m.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<int> RetryFailedAsync(CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var failed = await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Failed)
            .ToListAsync(ct);
        foreach (var message in failed)
        {
            message.Status = OutboxStatus.Pending;
            message.Attempts = 0;
            message.NotBeforeUtc = now;
            message.LastError = null;
        }

        await db.SaveChangesAsync(ct);
        if (failed.Count > 0)
        {
            signal.Notify();
        }

        return failed.Count;
    }
}
