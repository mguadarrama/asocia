using System.Globalization;
using Asocia.Core.Auth;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Modules;
using Asocia.Web.Resources.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Pages.Auth;

// Pedir el enlace magico. Siempre responde con el mismo mensaje, exista o
// no el email, para no revelar quien es socio.
[AllowAnonymous]
[EnableRateLimiting(AuthModule.MagicLinkPolicy)]
public sealed class LoginModel(
    IMagicLinkService magic,
    IEmailQueue queue,
    IEmailComposer composer,
    IAssociationSettingsProvider settings,
    IOptions<AuthOptions> options,
    ILogger<LoginModel> logger,
    IStringLocalizer<AuthText> localizer) : PageModel
{
    [BindProperty]
    public string Email { get; set; } = "";

    public bool Sent { get; private set; }

    public IActionResult OnGet(string? sent = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        Sent = sent == "1";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var result = await magic.RequestAsync(Email ?? "", cancellationToken);
        if (result is { Outcome: MagicLinkRequestOutcome.Sent, Member: not null, Token: not null })
        {
            await SendLinkAsync(result.Member, result.Token, cancellationToken);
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

        return RedirectToPage(new { sent = "1" });
    }

    private async Task SendLinkAsync(Member member, string token, CancellationToken ct)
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
            var link = $"{baseUrl}/Auth/Verify?token={token}";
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
