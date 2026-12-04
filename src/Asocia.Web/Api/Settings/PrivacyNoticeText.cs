using System.Text.RegularExpressions;
using Asocia.Core.Settings;
using Asocia.Web.Resources.Privacy;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Api.Settings;

// Texto del aviso de privacidad publico. Se comparte con el aviso que
// enlazan las invitaciones por email: si la asociacion no ha guardado uno,
// se compone el texto por defecto en el idioma de la peticion. El texto se
// devuelve en parrafos y React lo pinta como texto, nunca como HTML.
public static partial class PrivacyNoticeText
{
    [GeneratedRegex(@"\r?\n[ \t]*\r?\n", RegexOptions.CultureInvariant)]
    private static partial Regex ParagraphBreak();

    public static string Resolve(
        AssociationSettings settings,
        IStringLocalizer<PrivacyText> text)
    {
        if (!string.IsNullOrWhiteSpace(settings.PrivacyNotice))
        {
            return settings.PrivacyNotice;
        }

        var contact = string.IsNullOrWhiteSpace(settings.ContactEmail)
            ? text["Privacy_Default_Contact"].Value
            : settings.ContactEmail;
        return string.Format(text["Privacy_Default"].Value, settings.Name, contact);
    }

    public static IReadOnlyList<string> SplitParagraphs(string value) =>
        ParagraphBreak()
            .Split(value)
            .Select(paragraph => paragraph.Trim())
            .Where(paragraph => paragraph.Length > 0)
            .ToList();
}
