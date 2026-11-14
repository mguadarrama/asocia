using System.Text.RegularExpressions;
using Asocia.Core.Settings;
using Asocia.Web.Resources.Privacy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages;

// Aviso de privacidad público: sin login, porque tiene que poder
// consultarlo cualquiera antes de darse de alta. Es texto plano y se
// pinta codificado: nunca se interpreta el HTML que escriba la asociación.
[AllowAnonymous]
public sealed class PrivacyModel(
    IAssociationSettingsProvider settings,
    IStringLocalizer<PrivacyText> text) : PageModel
{
    public string AssociationName { get; private set; } = "";

    public IReadOnlyList<string> Paragraphs { get; private set; } = [];

    public IStringLocalizer<PrivacyText> L => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        AssociationName = association.Name;

        var notice = association.PrivacyNotice;
        if (string.IsNullOrWhiteSpace(notice))
        {
            var contact = string.IsNullOrWhiteSpace(association.ContactEmail)
                ? text["Privacy_Default_Contact"].Value
                : association.ContactEmail;
            notice = string.Format(text["Privacy_Default"].Value, association.Name, contact);
        }

        Paragraphs = SplitParagraphs(notice);
    }

    internal static IReadOnlyList<string> SplitParagraphs(string value) =>
        Regex.Split(value, @"\r?\n[ \t]*\r?\n")
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToList();
}
