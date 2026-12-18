using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Members;

// Invitaciones por email para entrar en la web. La invitación es solo un
// aviso con un enlace a la página de login: no lleva ningún token y no da
// acceso por sí sola. Aquí se decide a quién se invita y se marca
// InvitedAtUtc; el email (textos, idioma y cola) lo pone IMemberInvitationEmail.
public sealed class MemberInvitationService(
    AsociaDbContext db,
    IMemberInvitationEmail email,
    IOptions<AuthOptions> options,
    TimeProvider time,
    ILogger<MemberInvitationService> logger) : IMemberInvitationService
{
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

        await email.EnqueueAsync(member, baseUrl, ct);

        member.InvitedAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
