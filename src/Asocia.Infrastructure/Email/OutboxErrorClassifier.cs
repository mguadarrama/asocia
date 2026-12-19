using Asocia.Core.Email;
using MailKit.Net.Smtp;

namespace Asocia.Infrastructure.Email;

// Convierte el fallo del transporte SMTP en un codigo estable. El texto de
// la excepcion puede llevar el email del destinatario o la respuesta del
// servidor, asi que no se guarda ni se registra: solo el codigo.
public sealed class OutboxErrorClassifier : IEmailSendErrorClassifier
{
    public string Classify(Exception exception) => exception switch
    {
        MailKit.Security.AuthenticationException => OutboxErrorCodes.AuthFailed,
        SmtpCommandException => OutboxErrorCodes.Rejected,
        TimeoutException => OutboxErrorCodes.Timeout,
        OperationCanceledException => OutboxErrorCodes.Timeout,
        IOException => OutboxErrorCodes.Timeout,
        _ => OutboxErrorCodes.Unknown,
    };
}
