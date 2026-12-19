using Asocia.Core.Common;

namespace Asocia.Core.Audit;

// Registro de auditoría: guarda cada entrada con el instante de
// TimeProvider (no el de quien llama) y reenvía la lectura a
// IAuditQueryService.
public sealed class AuditLog(
    IAuditRepository entries,
    IAuditQueryService queries,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IAuditLog
{
    public const int MaxPageSize = 200;

    public async Task RecordAsync(AuditRecord record, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        entries.Add(new AuditEntry
        {
            OccurredAtUtc = time.GetUtcNow().UtcDateTime,
            ActorMemberId = record.ActorMemberId,
            ActorRoles = record.ActorRoles,
            Action = record.Action,
            TargetType = record.TargetType,
            TargetId = record.TargetId,
            Details = record.Details,
        });

        await unitOfWork.SaveChangesAsync(ct);
    }

    public Task<AuditPage> ListAsync(int page, int pageSize, CancellationToken ct = default) =>
        queries.ListAsync(page, Math.Clamp(pageSize, 1, MaxPageSize), ct);
}
