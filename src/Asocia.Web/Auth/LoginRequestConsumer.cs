using System.Globalization;
using Asocia.Core.Auth;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Auth;
using Asocia.Web.Resources.Auth;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Auth;

// Unico consumidor de la cola de login: saca cada email normalizado y
// llama a IssueAsync en su propio scope, asi el recuento de tokens por
// email queda serializado. Si emite token, compone el email en el idioma
// del socio y lo encola con prioridad alta. Los errores se registran sin
// el email ni el token y no tumban el servicio.
public sealed class LoginRequestConsumer(
    LoginRequestQueue queue,
    IServiceScopeFactory scopes,
    IEmailComposer composer,
    IAssociationSettingsProvider settings,
    IOptions<AuthOptions> options,
    IStringLocalizer<AuthText> localizer,
    ILogger<LoginRequestConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessOneAsync(email, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error al emitir el enlace magico; se descarta la peticion.");
            }
            finally
            {
                queue.CompleteItem();
            }
        }
    }

    private async Task ProcessOneAsync(string normalizedEmail, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
        var result = await magic.IssueAsync(normalizedEmail, ct);
        if (result is { Outcome: MagicLinkRequestOutcome.Sent, Member: not null, Token: not null })
        {
            await SendLinkAsync(scope.ServiceProvider, result.Member, result.Token, ct);
            logger.LogInformation(
                "Enlace magico generado para el socio {MemberId}.",
                result.Member.Id);
        }
        else
        {
            logger.LogInformation(
                "Solicitud de enlace magico sin envio ({Outcome}).",
                result.Outcome);
        }
    }

    private async Task SendLinkAsync(IServiceProvider services, Member member, string token, CancellationToken ct)
    {
        var minutes = Math.Max(1, options.Value.MagicLinkMinutes);
        var baseUrl = (options.Value.PublicBaseUrl ?? "").Trim().TrimEnd('/');
        if (baseUrl.Length == 0)
        {
            logger.LogError("Auth:PublicBaseUrl no esta configurado; no se puede enviar el enlace magico.");
            return;
        }

        var language = member.PreferredCulture == "ca" ? "ca" : "es";
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(language);
            var association = await settings.GetAsync(ct);
            var link = $"{baseUrl}/app/auth/verify?token={token}";
            var subject = localizer["MagicLinkEmail_Subject", association.Name].Value;
            var title = localizer["MagicLinkEmail_Title"].Value;
            var paragraphs = new List<string>
            {
                localizer["MagicLinkEmail_Expires", minutes].Value,
                localizer["MagicLinkEmail_Ignore"].Value,
            };
            var button = new EmailButton(localizer["MagicLinkEmail_Button"].Value, link);
            var footer = localizer["MagicLinkEmail_Footer", association.Name].Value;
            var body = await composer.ComposeAsync(title, paragraphs, button, footer, ct);
            var queue = services.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage(member.Email!, member.FullName, subject, body.Html, body.Text, "magic-link"),
                EmailPriority.High,
                ct);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
