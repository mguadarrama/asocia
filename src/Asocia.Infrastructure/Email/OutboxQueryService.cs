using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Email;

// Lectura de los fallidos para la pantalla de estado: proyectada, sin
// seguimiento y nunca con el cuerpo (puede llevar un enlace mágico).
public sealed class OutboxQueryService(AsociaDbContext db) : IOutboxQueryService
{
    public async Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(
        int take, CancellationToken ct = default) =>
        await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.Status == OutboxStatus.Failed)
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(take)
            .Select(m => new FailedOutboxMessage(
                m.Id, m.ToAddress, m.Subject, m.Attempts, m.LastError, m.CreatedAtUtc))
            .ToListAsync(ct);
}
