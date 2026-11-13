using Asocia.Core.Email;
using Asocia.Core.Settings;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Asocia.Infrastructure.Email;

// Transporte SMTP con MailKit. Pone From y Reply-To por separado y envia
// el email multiparte (texto + HTML). Si falta el nombre del remitente se
// usa el nombre de la asociacion, y si falta Reply-To el email de
// contacto de la asociacion.
public sealed class SmtpEmailTransport(
    IOptions<EmailOptions> options,
    IAssociationSettingsProvider settings) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var mime = await CreateMessageAsync(message, ct);

        var smtp = options.Value.Smtp;
        var host = smtp.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Falta Email:Smtp:Host en la configuracion.");
        }

        using var client = new SmtpClient();
        await client.ConnectAsync(host, smtp.Port, ParseSecurity(smtp.Security), ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(smtp.User))
            {
                await client.AuthenticateAsync(smtp.User, smtp.Password ?? "", ct);
            }

            await client.SendAsync(mime, ct);
        }
        finally
        {
            await client.DisconnectAsync(true, ct);
        }
    }

    // Genera el MimeMessage sin enviarlo: asi se puede probar que From y
    // Reply-To salen distintos sin necesitar un servidor SMTP.
    public async Task<MimeMessage> CreateMessageAsync(EmailMessage message, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var email = options.Value;
        if (string.IsNullOrWhiteSpace(email.Smtp.Host))
        {
            throw new InvalidOperationException("Falta Email:Smtp:Host en la configuracion.");
        }

        if (string.IsNullOrWhiteSpace(email.FromAddress))
        {
            throw new InvalidOperationException("Falta Email:FromAddress en la configuracion.");
        }

        var association = await settings.GetAsync(ct);
        var fromName = string.IsNullOrWhiteSpace(email.FromName) ? association.Name : email.FromName;
        var replyTo = string.IsNullOrWhiteSpace(email.ReplyTo) ? association.ContactEmail : email.ReplyTo;
        return BuildMessage(message, email.FromAddress, fromName, replyTo);
    }

    public static MimeMessage BuildMessage(
        EmailMessage message,
        string fromAddress,
        string fromName,
        string? replyTo)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(fromName, fromAddress));
        if (!string.IsNullOrWhiteSpace(replyTo))
        {
            mime.ReplyTo.Add(MailboxAddress.Parse(replyTo));
        }

        mime.To.Add(
            string.IsNullOrWhiteSpace(message.ToName)
                ? MailboxAddress.Parse(message.ToAddress)
                : new MailboxAddress(message.ToName, message.ToAddress));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder
        {
            TextBody = message.TextBody,
            HtmlBody = message.HtmlBody,
        }.ToMessageBody();
        return mime;
    }

    private static SecureSocketOptions ParseSecurity(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "sslonconnect" or "ssl" => SecureSocketOptions.SslOnConnect,
            "none" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };
}
