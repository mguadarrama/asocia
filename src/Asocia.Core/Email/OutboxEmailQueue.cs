using Asocia.Core.Common;

namespace Asocia.Core.Email;

// Cola real: guarda cada email como OutboxMessage en estado Pending, con
// los cuerpos cifrados, y avisa al despachador. Sustituye al stub
// LoggingEmailQueue (ver EmailModule).
public sealed class OutboxEmailQueue(
    IEmailOutboxRepository outbox,
    IUnitOfWork unitOfWork,
    IEmailBodyProtector protector,
    IOutboxNotifier notifier,
    TimeProvider time) : IEmailQueue
{
    public async Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var now = time.GetUtcNow().UtcDateTime;

        // La dirección del socio es única: si el destinatario es una ficha,
        // el mensaje se liga a ella. Así se puede borrar al anonimizarlo
        // aunque después cambie de email.
        var memberId = await outbox.FindMemberIdByAddressAsync(
            message.ToAddress.Trim().ToLowerInvariant(), ct);

        outbox.Add(
            new OutboxMessage
            {
                ToAddress = message.ToAddress,
                MemberId = memberId,
                ToName = message.ToName,
                Subject = message.Subject,
                HtmlBody = protector.Protect(message.HtmlBody),
                TextBody = protector.Protect(message.TextBody),
                Category = message.Category,
                Priority = priority,
                Status = OutboxStatus.Pending,
                Attempts = 0,
                NotBeforeUtc = now,
                CreatedAtUtc = now,
            });
        await unitOfWork.SaveChangesAsync(ct);
        notifier.Notify();
    }
}
