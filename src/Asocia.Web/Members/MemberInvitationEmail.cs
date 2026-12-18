using System.Globalization;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Resources.Members;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Members;

// Email de invitación: se compone con los textos del módulo en el idioma
// preferido del socio o, si no tiene, en el de la asociación, y se encola
// con prioridad Normal (nunca la de los enlaces mágicos), respetando el
// límite diario de la cola.
public sealed class MemberInvitationEmail(
    IEmailQueue queue,
    IEmailComposer composer,
    IAssociationSettingsProvider settings,
    IStringLocalizer<MembersText> text) : IMemberInvitationEmail
{
    public const string Category = MemberEmailCategories.Invitation;

    public async Task EnqueueAsync(Member member, string baseUrl, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentException.ThrowIfNullOrWhiteSpace(member.Email);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);

        var association = await settings.GetAsync(ct);
        var culture = !string.IsNullOrEmpty(member.PreferredCulture)
            ? member.PreferredCulture
            : association.DefaultCulture;
        var language = culture == "ca" ? "ca" : "es";

        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(language);
            var loginUrl = $"{baseUrl}/app/login?email={Uri.EscapeDataString(member.Email)}";
            var privacyUrl = $"{baseUrl}/app/privacy";
            var subject = text["Invite_Subject", association.Name].Value;
            var title = text["Invite_Title"].Value;
            var paragraphs = new List<string>
            {
                text["Invite_Body", association.Name].Value,
                text["Invite_Privacy", privacyUrl].Value,
            };
            var button = new EmailButton(text["Invite_Button"].Value, loginUrl);
            var footer = text["Invite_Footer", association.Name].Value;
            var body = await composer.ComposeAsync(title, paragraphs, button, footer, ct);
            await queue.EnqueueAsync(
                new EmailMessage(member.Email, member.FullName, subject, body.Html, body.Text, Category),
                EmailPriority.Normal,
                ct);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
