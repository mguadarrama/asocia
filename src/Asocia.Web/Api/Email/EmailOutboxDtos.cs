namespace Asocia.Web.Api.Email;

// Estado de la cola de emails. Solo destinatario y asunto: nunca el cuerpo,
// que puede llevar un enlace magico.
public sealed record OutboxResponse(
    OutboxStatsResponse Stats,
    IReadOnlyList<OutboxFailedResponse> FailedMessages);

public sealed record OutboxStatsResponse(
    int Pending,
    int SentToday,
    int Failed,
    int DailyLimit);

public sealed record OutboxFailedResponse(
    int Id,
    string ToAddress,
    string Subject,
    int Attempts,
    string? LastError,
    DateTime CreatedAtUtc);

public sealed record OutboxRetryResponse(int Retried);
