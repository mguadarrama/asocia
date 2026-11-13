using System.Net;
using Asocia.Core.Email;
using Asocia.Core.Settings;

namespace Asocia.Infrastructure.Email;

// Layout de email HTML sencillo con el nombre de la asociacion y un pie
// que explica por que el socio recibe el email. Todo el contenido
// variable se escapa en HTML; el pie llega ya localizado en el idioma
// del socio (ver EmailText).
public sealed class EmailComposer(IAssociationSettingsProvider settings) : IEmailComposer
{
    public async Task<EmailBody> ComposeAsync(
        string title,
        IReadOnlyList<string> paragraphs,
        EmailButton? button,
        string footer,
        CancellationToken ct = default)
    {
        var association = await settings.GetAsync(ct);
        var name = WebUtility.HtmlEncode(association.Name);
        var safeTitle = WebUtility.HtmlEncode(title);
        var safeFooter = WebUtility.HtmlEncode(footer);

        var bodyHtml = string.Concat(
            (paragraphs ?? []).Select(p => $"<p>{WebUtility.HtmlEncode(p)}</p>"));
        var buttonHtml = button is null
            ? ""
            : $"<p><a href=\"{WebUtility.HtmlEncode(button.Url)}\">{WebUtility.HtmlEncode(button.Text)}</a></p>";

        var html =
            "<!DOCTYPE html><html><body>"
            + $"<p><strong>{name}</strong></p>"
            + $"<h1>{safeTitle}</h1>"
            + bodyHtml
            + buttonHtml
            + $"<hr><p><small>{safeFooter}</small></p>"
            + "</body></html>";

        var lines = new List<string> { title, "" };
        lines.AddRange(paragraphs ?? []);
        if (button is not null)
        {
            lines.Add("");
            lines.Add($"{button.Text}: {button.Url}");
        }

        lines.Add("");
        lines.Add("---");
        lines.Add(footer);
        return new EmailBody(html, string.Join(Environment.NewLine, lines));
    }
}
