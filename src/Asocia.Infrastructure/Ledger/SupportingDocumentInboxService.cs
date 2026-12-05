using Asocia.Core.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Ledger;

// Proceso en segundo plano del buzon de justificantes. Sin Inbox:Imap:Host
// no se conecta a nada ni entra en el bucle: el buzon esta apagado. Con
// buzon configurado hace una vuelta cada PollSeconds. Los errores ya los
// anota InboxProcessor; aqui solo se evita que una excepcion pare el bucle
// o tumbe la app.
public sealed class SupportingDocumentInboxService(
    IServiceScopeFactory scopes,
    IOptions<InboxOptions> options,
    InboxStatusStore status,
    TimeProvider time,
    ILogger<SupportingDocumentInboxService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            logger.LogInformation(
                "Buzon de justificantes apagado (falta Inbox:Imap:Host).");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<InboxProcessor>();
                await processor.ProcessOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var at = time.GetUtcNow().UtcDateTime;
                status.MarkError(InboxErrorCodes.Unknown, at);
                logger.LogWarning(
                    "Buzon de justificantes: error inesperado {ExceptionType}; se reintenta en la siguiente vuelta.",
                    ex.GetType().Name);
            }

            var seconds = Math.Max(5, options.Value.Imap.PollSeconds);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
