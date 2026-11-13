namespace Asocia.Core.Members;

// Invitaciones por email para entrar en la web. La invitación es solo un
// aviso con un enlace a la página de login: no lleva ningún token y no da
// acceso por sí sola. Se envía con prioridad Normal (nunca la de los
// enlaces mágicos) y respeta el límite diario de la cola.
public interface IMemberInvitationService
{
    // Invita a un socio activo con email. Devuelve false (sin encolar nada
    // ni marcar InvitedAtUtc) si el socio está de baja o no tiene email.
    Task<bool> InviteAsync(int memberId, CancellationToken ct = default);

    // Invita a todos los socios activos que no han entrado nunca y tienen
    // email. Devuelve cuántas invitaciones se han puesto en la cola.
    Task<int> InviteNeverLoggedInAsync(CancellationToken ct = default);
}
