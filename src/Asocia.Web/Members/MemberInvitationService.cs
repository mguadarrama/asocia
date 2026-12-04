using System.Globalization;
using Asocia.Core.Auth;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Resources.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Members;

// Invitaciones por email para entrar en la web. La invitación es solo un
// aviso con un enlace a la página de login: no lleva ningún token y no da
// acceso por sí sola. Se encola con prioridad Normal (nunca la de los
// enlaces mágicos) y respeta el límite diario de la cola. El email sale en
// el idioma preferido del socio o, si no tiene, en el de la asociación.
public sealed class MemberInvitationService(
    AsociaDbContext db,
    IEmailQueue queue,
    IEmailComposer composer,
    IAssociationSettingsProvider settings,
    IOptions<AuthOptions> options,
    TimeProvider time,
    IStringLocalizer<MembersText> text,
    ILogger<MemberInvitationService> logger) : IMemberInvitationService
{
    public const string Category = MemberEmailCategories.Invitation;

    public async Task<bool> InviteAsync(int memberId, CancellationToken ct = default)
    {
        // Las cuentas técnicas no son socios: no se invitan desde el
        // registro (solo desde Ajustes → Roles, como cualquier acceso).
        var member = await db.Members.OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");
        return await InviteMemberAsync(member, ct);
    }

    public async Task<int> InviteNeverLoggedInAsync(CancellationToken ct = default)
    {
        // El filtro «No han entrado nunca» es de socios, no de cuentas
        // técnicas: se invita exactamente a lo que enseña la lista.
        var members = await db.Members
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null && m.LastLoginAtUtc == null && m.Email != null)
            .OrderBy(m => m.MemberNumber)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var member in members)
        {
            if (await InviteMemberAsync(member, ct))
            {
                sent++;
            }
        }

        return sent;
    }

    private async Task<bool> InviteMemberAsync(Member member, CancellationToken ct)
    {
        // Ni los socios de baja ni los socios sin email reciben invitación.
        if (!member.IsActive || member.Email is null)
        {
            return false;
        }

        var baseUrl = (options.Value.PublicBaseUrl ?? "").Trim().TrimEnd('/');
        if (baseUrl.Length == 0)
        {
            logger.LogError("Auth:PublicBaseUrl no esta configurado; no se puede enviar la invitacion.");
            return false;
        }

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

        member.InvitedAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
