using Asocia.Core.Email;
using Microsoft.Extensions.Logging;

namespace Asocia.Infrastructure.Email;

// Stub de la tarea 001: solo escribe una linea en el log.
// La tarea 011 hace la cola real y el transporte SMTP.
public sealed class LoggingEmailQueue(ILogger<LoggingEmailQueue> logger) : IEmailQueue
{
    public Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default)
    {
        logger.LogInformation(
            "Email encolado ({Priority}) para {ToAddress}: {Subject}",
            priority,
            message.ToAddress,
            message.Subject);
        return Task.CompletedTask;
    }
}
