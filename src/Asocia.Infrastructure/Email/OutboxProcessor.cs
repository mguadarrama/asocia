using System.Security.Cryptography;
using Asocia.Core.Email;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Email;

// Estadisticas para la pagina de estado de la cola.
public sealed record OutboxStats(int Pending, int SentToday, int Failed, int DailyLimit);

// Una pasada de envio: elige los Pending cuyo NotBeforeUtc ya paso, por
// Priority y CreatedAtUtc, y los envia de uno en uno (SQLite solo admite
// un escritor). Scoped: el dispatcher abre su propio scope por pasada.
// Los cuerpos viajan cifrados en la base de datos y se descifran justo
// antes de enviar.
public sealed class OutboxProcessor(
    AsociaDbContext db,
    IEmailTransport transport,
    IOptions<EmailOptions> options,
    IAssociationSettingsProvider settings,
    TimeProvider time,
    ILogger<OutboxProcessor> logger,
    IDataProtectionProvider protection)
{
    // Esperas entre reintentos: 1, 5, 30 y 120 minutos.
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromMinutes(120),
    ];

    // Tamano de lote de cada consulta. La pasada vuelve a preguntar a la
    // base de datos en cada vuelta para que un High encolado a mitad de
    // una pasada larga salga en el lote siguiente y no espere a cientos
    // de Bulk.
    private const int BatchSize = 10;

    public static TimeSpan DelayForAttempt(int attempts) =>
        RetryDelays[Math.Clamp(attempts - 1, 0, RetryDelays.Length - 1)];

    public bool IsConfigured()
    {
        var email = options.Value;
        return !string.IsNullOrWhiteSpace(email.Smtp.Host)
            && !string.IsNullOrWhiteSpace(email.FromAddress);
    }

    public async Task<OutboxStats> GetStatsAsync(CancellationToken ct = default)
    {
        var (startUtc, endUtc) = await TodayBoundsUtcAsync(ct);
        var pending = await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Pending, ct);
        var failed = await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Failed, ct);
        var sentToday = await db.OutboxMessages.CountAsync(
            m => m.Status == OutboxStatus.Sent && m.SentAtUtc >= startUtc && m.SentAtUtc < endUtc,
            ct);
        return new OutboxStats(pending, sentToday, failed, options.Value.DailyLimit);
    }

    // Devuelve cuantos emails ha enviado en esta pasada. Sin configuracion
    // SMTP no envia nada: los emails se quedan en Pending.
    public async Task<int> ProcessOnceAsync(CancellationToken ct = default)
    {
        var email = options.Value;
        if (!IsConfigured())
        {
            return 0;
        }

        var (startUtc, endUtc) = await TodayBoundsUtcAsync(ct);
        var sentToday = await db.OutboxMessages.CountAsync(
            m => m.Status == OutboxStatus.Sent && m.SentAtUtc >= startUtc && m.SentAtUtc < endUtc,
            ct);

        var sent = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            // El instante se lee en cada vuelta: un mensaje encolado
            // durante la pasada (NotBeforeUtc = ahora) ya sale en el
            // lote siguiente, y uno que falla (NotBeforeUtc futuro) no
            // vuelve a salir en esta pasada, asi que no hay bucle infinito.
            var now = time.GetUtcNow().UtcDateTime;
            var batch = await db.OutboxMessages
                .Where(m => m.Status == OutboxStatus.Pending && m.NotBeforeUtc <= now)
                .OrderBy(m => m.Priority)
                .ThenBy(m => m.CreatedAtUtc)
                .ThenBy(m => m.Id)
                .Take(BatchSize)
                .ToListAsync(ct);

            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                if (email.DailyLimit > 0 && sentToday >= email.DailyLimit)
                {
                    logger.LogWarning(
                        "Limite diario de emails alcanzado ({DailyLimit}); el resto queda para manana.",
                        email.DailyLimit);
                    return sent;
                }

                string htmlBody;
                string textBody;
                try
                {
                    var protector = protection.CreateProtector(EmailBodyProtection.Purpose);
                    htmlBody = protector.Unprotect(row.HtmlBody);
                    textBody = protector.Unprotect(row.TextBody);
                }
                catch (CryptographicException ex)
                {
                    // Cuerpo ilegible (no cifrado con estas claves): a
                    // fallido sin reintentos. En el log solo el Id, nunca
                    // el contenido.
                    row.Status = OutboxStatus.Failed;
                    row.Attempts = email.MaxAttempts;
                    row.LastError = Truncate("CryptographicException: cuerpo no descifrable", 1000);
                    logger.LogWarning(
                        ex,
                        "Email {OutboxId} con cuerpo no descifrable; queda como Failed sin reintentos.",
                        row.Id);
                    await db.SaveChangesAsync(ct);
                    continue;
                }

                var envelope = new EmailMessage(
                    row.ToAddress,
                    row.ToName,
                    row.Subject,
                    htmlBody,
                    textBody,
                    row.Category);
                try
                {
                    await transport.SendAsync(envelope, ct);
                    row.Status = OutboxStatus.Sent;
                    row.SentAtUtc = time.GetUtcNow().UtcDateTime;
                    row.LastError = null;
                    sent++;
                    sentToday++;
                }
                catch (Exception ex)
                {
                    row.Attempts++;
                    row.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}", 1000);
                    if (row.Attempts >= email.MaxAttempts)
                    {
                        row.Status = OutboxStatus.Failed;
                        logger.LogWarning(
                            ex,
                            "Email a {ToAddress} fallido tras {Attempts} intentos; queda como Failed.",
                            row.ToAddress,
                            row.Attempts);
                    }
                    else
                    {
                        row.NotBeforeUtc = time.GetUtcNow().UtcDateTime + DelayForAttempt(row.Attempts);
                        logger.LogInformation(
                            ex,
                            "Email a {ToAddress} fallido (intento {Attempts}); reintento a las {NotBeforeUtc:u}.",
                            row.ToAddress,
                            row.Attempts,
                            row.NotBeforeUtc);
                    }
                }

                await db.SaveChangesAsync(ct);
            }
        }

        return sent;
    }

    // Inicio y fin del dia actual (en la zona horaria de la asociacion),
    // expresados en UTC para filtrar en SQL.
    private async Task<(DateTime StartUtc, DateTime EndUtc)> TodayBoundsUtcAsync(CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        var zone = ResolveTimeZone(association.TimeZoneId, logger);
        var localNow = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var startLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, 0, 0, 0, DateTimeKind.Unspecified);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(1), zone);
        return (startUtc, endUtc);
    }

    // En Windows los IDs IANA (Europe/Madrid) no existen: se convierten a
    // ID de Windows. Si todo falla, UTC con aviso en el log.
    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId, ILogger? log = null)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException || ex is InvalidTimeZoneException)
            {
            }

            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId)
                && windowsId is not null)
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                }
                catch (Exception ex) when (ex is TimeZoneNotFoundException || ex is InvalidTimeZoneException)
                {
                }
            }
        }

        log?.LogWarning(
            "Zona horaria desconocida ({TimeZoneId}); se usa UTC para el limite diario.",
            timeZoneId);
        return TimeZoneInfo.Utc;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
