using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Email;

// Cola real: guarda cada email como OutboxMessage en estado Pending.
// Scoped porque usa AsociaDbContext. Sustituye al stub LoggingEmailQueue
// de la tarea 001 (ver EmailModule). Los cuerpos se guardan cifrados con
// Data Protection para que un enlace magico en la base de datos no sirva
// sin las claves de <DataPath>/keys.
public sealed class EfEmailQueue(
    AsociaDbContext db,
    TimeProvider time,
    OutboxSignal signal,
    IDataProtectionProvider protection) : IEmailQueue
{
    private readonly IDataProtector _protector = protection.CreateProtector(EmailBodyProtection.Purpose);

    public async Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var now = time.GetUtcNow().UtcDateTime;

        // La dirección del socio es única: si el destinatario es una ficha,
        // el mensaje se liga a ella. Así se puede borrar al anonimizarlo
        // aunque después cambie de email.
        var toAddress = message.ToAddress.Trim().ToLowerInvariant();
        var memberId = await db.Members
            .AsNoTracking()
            .Where(m => m.Email == toAddress)
            .Select(m => (int?)m.Id)
            .FirstOrDefaultAsync(ct);

        db.OutboxMessages.Add(
            new OutboxMessage
            {
                ToAddress = message.ToAddress,
                MemberId = memberId,
                ToName = message.ToName,
                Subject = message.Subject,
                HtmlBody = _protector.Protect(message.HtmlBody),
                TextBody = _protector.Protect(message.TextBody),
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
