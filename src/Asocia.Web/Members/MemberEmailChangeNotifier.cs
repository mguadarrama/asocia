using System.Globalization;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Resources.Members;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Members;

// Aviso al email antiguo cuando se cambia el correo de una persona con
// cargo. El email es la llave del login: si alguien se lo cambia sin que la
// persona lo sepa, tiene que poder avisar a la Junta. Se encola con la
// prioridad normal y en el idioma del socio (o el de la asociacion).
public sealed class MemberEmailChangeNotifier(
    IEmailQueue queue,
    IEmailComposer composer,
    IAssociationSettingsProvider settings,
    IStringLocalizer<MembersText> text) : IMemberEmailChangeNotifier
{
    public const string Category = MemberEmailCategories.EmailChange;

    public async Task NotifyAsync(Member member, string oldEmail, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentException.ThrowIfNullOrWhiteSpace(oldEmail);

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
            var subject = text["EmailChange_Subject", association.Name].Value;
            var title = text["EmailChange_Title"].Value;
            var paragraphs = new List<string>
            {
                text["EmailChange_Body", association.Name].Value,
            };
            var footer = text["EmailChange_Footer", association.Name].Value;
            var body = await composer.ComposeAsync(title, paragraphs, null, footer, ct);

            await queue.EnqueueAsync(
                new EmailMessage(oldEmail, member.FullName, subject, body.Html, body.Text, Category),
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
