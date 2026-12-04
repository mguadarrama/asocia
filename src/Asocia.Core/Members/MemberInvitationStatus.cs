namespace Asocia.Core.Members;

// Estado del ultimo email de invitacion de la ficha, sacado de la cola
// (OutboxMessage). Son cadenas porque viajan tal cual al cliente.
public static class MemberInvitationStatus
{
    public const string None = "none";

    public const string Pending = "pending";

    public const string Sent = "sent";

    public const string Failed = "failed";
}
