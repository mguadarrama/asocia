namespace Asocia.Core.Email;

// Estadísticas de la cola: pendientes, enviados hoy (en la zona horaria de
// la asociación), fallidos y límite diario configurado (0 = sin límite).
public sealed record OutboxStats(int Pending, int SentToday, int Failed, int DailyLimit);

// Un email fallido para la tabla de estado. Nunca incluye el cuerpo: puede
// llevar un enlace mágico.
public sealed record FailedOutboxMessage(
    int Id,
    string ToAddress,
    string Subject,
    int Attempts,
    string? LastError,
    DateTime CreatedAtUtc);
