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

    // Los mismos párrafos, troceados para que los emails no salgan en claro
    // en el HTML (ver SplitEmails).
    public IReadOnlyList<IReadOnlyList<TextSegment>> Blocks { get; private set; } = [];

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
        Blocks = Paragraphs.Select(SplitEmails).ToList();
    }

    // Trozo de párrafo: texto normal o, si User y Domain tienen valor, un
    // email. El email nunca se escribe tal cual en el HTML: va al revés en
    // atributos data-* y un script (protected-email.js) monta el enlace al
    // cargar. Sin JavaScript se lee «usuario [arroba] dominio [punto] com».
    // Así los robots que recogen direcciones del HTML no lo encuentran.
    public sealed record TextSegment(string Text, string? User = null, string? Domain = null)
    {
        public bool IsEmail => User is not null && Domain is not null;
    }

    private static readonly Regex EmailPattern = new(
        @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}",
        RegexOptions.CultureInvariant);

    public static IReadOnlyList<TextSegment> SplitEmails(string paragraph)
    {
        var segments = new List<TextSegment>();
        var last = 0;
        foreach (Match match in EmailPattern.Matches(paragraph))
        {
            if (match.Index > last)
            {
                segments.Add(new TextSegment(paragraph[last..match.Index]));
            }

            var at = match.Value.IndexOf('@');
            segments.Add(new TextSegment(match.Value, match.Value[..at], match.Value[(at + 1)..]));
            last = match.Index + match.Length;
        }

        if (last < paragraph.Length)
        {
            segments.Add(new TextSegment(paragraph[last..]));
        }

        return segments;
    }

    public static string Reverse(string value)
    {
        var chars = value.ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    internal static IReadOnlyList<string> SplitParagraphs(string value) =>
        Regex.Split(value, @"\r?\n[ \t]*\r?\n")
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToList();
}
