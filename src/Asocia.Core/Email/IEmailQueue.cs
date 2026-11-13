namespace Asocia.Core.Email;

public interface IEmailQueue
{
    Task EnqueueAsync(EmailMessage message, EmailPriority priority, CancellationToken ct = default);
}
