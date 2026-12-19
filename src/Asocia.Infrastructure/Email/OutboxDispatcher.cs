using Asocia.Core.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Email;

// Proceso en segundo plano que envia la cola: despierta cada PollSeconds
// o cuando se encola un email. Nunca tumba la app: los errores se
// registran y se reintentan en la siguiente pasada.
public sealed class OutboxDispatcher(
    IServiceScopeFactory scopes,
    OutboxSignal signal,
    IOptionsMonitor<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var email = options.CurrentValue;
        if (environment.IsProduction() && IsMissing(email))
        {
            logger.LogWarning(
                "Email sin configurar (falta Email:Smtp:Host o Email:FromAddress): "
                + "la aplicacion arranca igual y los emails se quedan en la cola hasta que se configure el SMTP.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor>();
                await processor.ProcessOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error al procesar la cola de emails; se reintentara en la siguiente pasada.");
            }

            var poll = TimeSpan.FromSeconds(Math.Max(1, options.CurrentValue.PollSeconds));
            try
            {
                await signal.WaitAsync(poll, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private static bool IsMissing(EmailOptions email) =>
        string.IsNullOrWhiteSpace(email.Smtp.Host) || string.IsNullOrWhiteSpace(email.FromAddress);
}
