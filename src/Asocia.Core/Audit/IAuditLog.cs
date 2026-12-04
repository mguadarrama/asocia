namespace Asocia.Core.Audit;

// Una entrada que se quiere registrar. El instante lo pone el servicio con
// TimeProvider, no quien llama.
public sealed record AuditRecord(
    string Action,
    int? ActorMemberId,
    string ActorRoles,
    string? TargetType = null,
    string? TargetId = null,
    string? Details = null);

// Entrada leida para la pantalla de Configuracion -> Registro. El nombre del
// actor se resuelve al leer, asi que no se guarda duplicado.
public sealed record AuditEntryView(
    int Id,
    DateTime OccurredAtUtc,
    int? ActorMemberId,
    string? ActorName,
    string ActorRoles,
    string Action,
    string? TargetType,
    string? TargetId,
    string? Details);

// Pagina del registro, de la mas reciente a la mas antigua.
public sealed record AuditPage(
    IReadOnlyList<AuditEntryView> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public interface IAuditLog
{
    Task RecordAsync(AuditRecord record, CancellationToken ct = default);

    Task<AuditPage> ListAsync(int page, int pageSize, CancellationToken ct = default);
}
