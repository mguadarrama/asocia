using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Email;

// IEmailOutboxRepository sobre el AsociaDbContext del scope.
public sealed class EfEmailOutboxRepository(AsociaDbContext db) : IEmailOutboxRepository
{
    public Task<int?> FindMemberIdByAddressAsync(string normalizedAddress, CancellationToken ct = default) =>
        db.Members
            .AsNoTracking()
            .Where(m => m.Email == normalizedAddress)
            .Select(m => (int?)m.Id)
            .FirstOrDefaultAsync(ct);

    // Priority se guarda como entero (High = 0), así que ORDER BY Priority
    // pone los enlaces mágicos delante de los avisos masivos.
    public async Task<IReadOnlyList<OutboxMessage>> ListDueAsync(
        DateTime nowUtc, int take, CancellationToken ct = default) =>
        await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Pending && m.NotBeforeUtc <= nowUtc)
            .OrderBy(m => m.Priority)
            .ThenBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.Id)
            .Take(take)
            .ToListAsync(ct);

    public Task<int> CountSentBetweenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
        db.OutboxMessages.CountAsync(
            m => m.Status == OutboxStatus.Sent && m.SentAtUtc >= fromUtc && m.SentAtUtc < toUtc,
            ct);

    public Task<int> CountByStatusAsync(OutboxStatus status, CancellationToken ct = default) =>
        db.OutboxMessages.CountAsync(m => m.Status == status, ct);

    public async Task<IReadOnlyList<OutboxMessage>> ListFailedAsync(CancellationToken ct = default) =>
        await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Failed)
            .ToListAsync(ct);

    public void Add(OutboxMessage message) => db.OutboxMessages.Add(message);
}
