namespace Asocia.Core.Members;

// Puerto de salida con la dirección pública de la web que llevan las
// invitaciones (Auth:PublicBaseUrl). Lo implementa
// AuthOptionsMemberInvitationLink.
public interface IMemberInvitationLink
{
    // La dirección sin espacios ni barra final, o null si no está
    // configurada. En ese caso el adaptador deja el error en el log.
    string? GetBaseUrl();
}
