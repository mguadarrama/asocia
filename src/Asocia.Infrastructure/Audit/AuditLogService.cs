using Asocia.Core.Audit;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Audit;

// Guarda y lee el registro de auditoria. El instante sale de TimeProvider y
// el nombre del actor se resuelve al leer, no se guarda.
public sealed class AuditLogService(AsociaDbContext db, TimeProvider time) : IAuditLog
{
    public async Task RecordAsync(AuditRecord record, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        db.AuditEntries.Add(new AuditEntry
        {
            OccurredAtUtc = time.GetUtcNow().UtcDateTime,
            ActorMemberId = record.ActorMemberId,
            ActorRoles = record.ActorRoles,
            Action = record.Action,
            TargetType = record.TargetType,
            TargetId = record.TargetId,
            Details = record.Details,
        });

        await db.SaveChangesAsync(ct);
    }

    public async Task<AuditPage> ListAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        var size = Math.Clamp(pageSize, 1, 200);
        var totalCount = await db.AuditEntries.CountAsync(ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)size));
        var pageNumber = Math.Clamp(page, 1, totalPages);

        var rows = await db.AuditEntries
            .AsNoTracking()
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip((pageNumber - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        var actorIds = rows
            .Where(e => e.ActorMemberId.HasValue)
            .Select(e => e.ActorMemberId!.Value)
            .Distinct()
            .ToList();

        var actorNames = actorIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.Members
                .AsNoTracking()
                .Where(m => actorIds.Contains(m.Id))
                .Select(m => new { m.Id, m.FirstName, m.LastName })
                .ToDictionaryAsync(
                    m => m.Id, m => $"{m.FirstName} {m.LastName}".Trim(), ct);

        return new AuditPage(
            [.. rows.Select(e => new AuditEntryView(
                e.Id,
                e.OccurredAtUtc,
                e.ActorMemberId,
                e.ActorMemberId is { } actorId && actorNames.TryGetValue(actorId, out var name)
                    ? name
                    : null,
                e.ActorRoles,
                e.Action,
                e.TargetType,
                e.TargetId,
                e.Details))],
            totalCount,
            pageNumber,
            size,
            totalPages);
    }
}
