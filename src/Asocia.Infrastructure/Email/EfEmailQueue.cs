using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;

namespace Asocia.Infrastructure.Email;

// Cola real: guarda cada email como OutboxMessage en estado Pending.
// Scoped porque usa AsociaDbContext. Sustituye al stub LoggingEmailQueue
// de la tarea 001 (ver EmailModule).
public sealed class EfEmailQueue(AsociaDbContext db, TimeProvider time, OutboxSignal signal) : IEmailQueue
{
    public async Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var now = time.GetUtcNow().UtcDateTime;
        db.OutboxMessages.Add(
            new OutboxMessage
            {
                ToAddress = message.ToAddress,
                ToName = message.ToName,
                Subject = message.Subject,
                HtmlBody = message.HtmlBody,
                TextBody = message.TextBody,
                Category = message.Category,
                Priority = priority,
                Status = OutboxStatus.Pending,
                Attempts = 0,
                NotBeforeUtc = now,
                CreatedAtUtc = now,
            });
        await db.SaveChangesAsync(ct);
        signal.Notify();
    }
}
