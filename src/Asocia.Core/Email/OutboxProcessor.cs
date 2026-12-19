using Asocia.Core.Common;
using Asocia.Core.Settings;

namespace Asocia.Core.Email;

// Una pasada de envío de la cola: elige los Pending cuyo NotBeforeUtc ya
// pasó, por Priority (los enlaces mágicos primero) y CreatedAtUtc, y los
// envía de uno en uno (SQLite solo admite un escritor). Respeta el límite
// diario (el resto queda para otro día), reintenta con esperas crecientes y
// da por fallido un email tras MaxAttempts. Scoped: el despachador abre su
// propio scope por pasada. Los cuerpos viajan cifrados y se descifran justo
// antes de enviar.
public sealed class OutboxProcessor(
    IEmailOutboxRepository outbox,
    IUnitOfWork unitOfWork,
    IEmailTransport transport,
    IEmailOutboxSettings settings,
    IAssociationClock clock,
    IEmailBodyProtector protector,
    IEmailSendErrorClassifier errors,
    IEmailOutboxMonitor monitor,
    TimeProvider time)
{
    // Esperas entre reintentos: 1, 5, 30 y 120 minutos.
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromMinutes(120),
    ];

    // Tamaño de lote de cada consulta. La pasada vuelve a preguntar en cada
    // vuelta para que un High encolado a mitad de una pasada larga salga en
    // el lote siguiente y no espere a cientos de Bulk.
    private const int BatchSize = 10;

    public static TimeSpan DelayForAttempt(int attempts) =>
        RetryDelays[Math.Clamp(attempts - 1, 0, RetryDelays.Length - 1)];

    public bool IsConfigured() => settings.IsConfigured;

    public async Task<OutboxStats> GetStatsAsync(CancellationToken ct = default)
    {
        var today = await clock.TodayRangeUtcAsync(ct);
        var pending = await outbox.CountByStatusAsync(OutboxStatus.Pending, ct);
        var failed = await outbox.CountByStatusAsync(OutboxStatus.Failed, ct);
        var sentToday = await outbox.CountSentBetweenAsync(today.StartUtc, today.EndUtc, ct);
        return new OutboxStats(pending, sentToday, failed, settings.DailyLimit);
    }

    // Devuelve cuántos emails ha enviado en esta pasada. Sin configuración
    // SMTP no envía nada: los emails se quedan en Pending.
    public async Task<int> ProcessOnceAsync(CancellationToken ct = default)
    {
        if (!IsConfigured())
        {
            return 0;
        }

        var dailyLimit = settings.DailyLimit;
        var maxAttempts = settings.MaxAttempts;
        var today = await clock.TodayRangeUtcAsync(ct);
        var sentToday = await outbox.CountSentBetweenAsync(today.StartUtc, today.EndUtc, ct);

        var sent = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            // El instante se lee en cada vuelta: un mensaje encolado durante
            // la pasada (NotBeforeUtc = ahora) ya sale en el lote siguiente,
            // y uno que falla (NotBeforeUtc futuro) no vuelve a salir en esta
            // pasada, así que no hay bucle infinito.
            var batch = await outbox.ListDueAsync(time.GetUtcNow().UtcDateTime, BatchSize, ct);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var row in batch)
            {
                if (dailyLimit > 0 && sentToday >= dailyLimit)
                {
                    monitor.DailyLimitReached(dailyLimit);
                    return sent;
                }

                if (!protector.TryUnprotect(row.HtmlBody, out var htmlBody)
                    || !protector.TryUnprotect(row.TextBody, out var textBody))
                {
                    // Cuerpo ilegible (no cifrado con estas claves): a
                    // fallido sin reintentos.
                    row.Status = OutboxStatus.Failed;
                    row.Attempts = maxAttempts;
                    row.LastError = OutboxErrorCodes.BodyUnreadable;
                    monitor.BodyUnreadable(row.Id);
                    await unitOfWork.SaveChangesAsync(ct);
                    continue;
                }

                var envelope = new EmailMessage(
                    row.ToAddress, row.ToName, row.Subject, htmlBody, textBody, row.Category);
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
                    row.LastError = errors.Classify(ex);
                    if (row.Attempts >= maxAttempts)
                    {
                        row.Status = OutboxStatus.Failed;
                        monitor.GaveUp(row.Id, row.Attempts, row.LastError);
                    }
                    else
                    {
                        row.NotBeforeUtc = time.GetUtcNow().UtcDateTime + DelayForAttempt(row.Attempts);
                        monitor.WillRetry(row.Id, row.Attempts, row.LastError, row.NotBeforeUtc);
                    }
                }

                await unitOfWork.SaveChangesAsync(ct);
            }
        }

        return sent;
    }
}
