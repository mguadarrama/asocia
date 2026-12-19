using System.Security.Cryptography;
using Asocia.Core.Email;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Email;

// IEmailOutboxSettings sobre la sección «Email» de la configuración.
public sealed class OptionsEmailOutboxSettings(IOptions<EmailOptions> options) : IEmailOutboxSettings
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(options.Value.Smtp.Host)
        && !string.IsNullOrWhiteSpace(options.Value.FromAddress);

    public int DailyLimit => options.Value.DailyLimit;

    public int MaxAttempts => options.Value.MaxAttempts;
}

// IEmailBodyProtector con Data Protection. Las claves viven en
// <DataPath>/keys, fuera de app.db y de sus copias.
public sealed class DataProtectionEmailBodyProtector(IDataProtectionProvider protection) : IEmailBodyProtector
{
    private readonly IDataProtector _protector = protection.CreateProtector(EmailBodyProtection.Purpose);

    public string Protect(string plainText) => _protector.Protect(plainText);

    public bool TryUnprotect(string protectedText, out string plainText)
    {
        try
        {
            plainText = _protector.Unprotect(protectedText);
            return true;
        }
        catch (CryptographicException)
        {
            plainText = "";
            return false;
        }
    }
}

// IEmailOutboxMonitor sobre el log. Sin excepciones ni direcciones: el texto
// de MailKit puede llevar el destinatario. Solo el id y el código.
public sealed class LoggingEmailOutboxMonitor(ILogger<OutboxProcessor> logger) : IEmailOutboxMonitor
{
    public void DailyLimitReached(int dailyLimit) =>
        logger.LogWarning(
            "Limite diario de emails alcanzado ({DailyLimit}); el resto queda para manana.",
            dailyLimit);

    public void BodyUnreadable(int outboxId) =>
        logger.LogWarning(
            "Email {OutboxId} con cuerpo no descifrable; queda como Failed sin reintentos.",
            outboxId);

    public void GaveUp(int outboxId, int attempts, string errorCode) =>
        logger.LogWarning(
            "Email {OutboxId} fallido tras {Attempts} intentos ({ErrorCode}); queda como Failed.",
            outboxId,
            attempts,
            errorCode);

    public void WillRetry(int outboxId, int attempts, string errorCode, DateTime notBeforeUtc) =>
        logger.LogInformation(
            "Email {OutboxId} fallido (intento {Attempts}, {ErrorCode}); reintento a las {NotBeforeUtc:u}.",
            outboxId,
            attempts,
            errorCode,
            notBeforeUtc);
}
