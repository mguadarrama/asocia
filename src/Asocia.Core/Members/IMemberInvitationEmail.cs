namespace Asocia.Core.Members;

// Compone el email de invitación en el idioma del socio (o el de la
// asociación) y lo encola con prioridad Normal. La implementación vive en
// la web porque usa los textos del módulo; la selección de socios y la
// marca InvitedAtUtc las hace IMemberInvitationService.
public interface IMemberInvitationEmail
{
    // El socio tiene email. baseUrl es la dirección pública de la web, ya
    // sin espacios ni barra final.
    Task EnqueueAsync(Member member, string baseUrl, CancellationToken ct = default);
}
