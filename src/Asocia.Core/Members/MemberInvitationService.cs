using Asocia.Core.Common;

namespace Asocia.Core.Members;

// Invitaciones por email para entrar en la web. La invitación es solo un
// aviso con un enlace a la página de login: no lleva ningún token y no da
// acceso por sí sola. Aquí se decide a quién se invita y se marca
// InvitedAtUtc; el email (textos, idioma y cola) lo pone
// IMemberInvitationEmail y la dirección pública, IMemberInvitationLink.
public sealed class MemberInvitationService(
    IMemberRepository members,
    IMemberInvitationEmail email,
    IMemberInvitationLink link,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IMemberInvitationService
{
    public async Task<bool> InviteAsync(int memberId, CancellationToken ct = default)
    {
        // Las cuentas técnicas no son socios: no se invitan desde el
        // registro (solo desde Ajustes → Roles, como cualquier acceso).
        var member = await members.FindRealMemberAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");
        return await InviteMemberAsync(member, ct);
    }

    public async Task<int> InviteNeverLoggedInAsync(CancellationToken ct = default)
    {
        // El filtro «No han entrado nunca» es de socios, no de cuentas
        // técnicas: se invita exactamente a lo que enseña la lista.
        var pending = await members.ListActiveNeverLoggedInWithEmailAsync(ct);

        var sent = 0;
        foreach (var member in pending)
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

        var baseUrl = link.GetBaseUrl();
        if (baseUrl is null)
        {
            return false;
        }

        await email.EnqueueAsync(member, baseUrl, ct);

        member.InvitedAtUtc = time.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}
