namespace Asocia.Core.Email;

public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}
