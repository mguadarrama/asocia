namespace Asocia.Core.Members;

// Motivos por los que no se puede anonimizar a un socio. La página los
// traduce: el servicio nunca devuelve textos de interfaz.
public enum MemberAnonymizationError
{
    NotLeft,
    AlreadyAnonymized,
    AdminNotFound,
    AdminNotActive,
    NotAMember,
}

public sealed class MemberAnonymizationException(MemberAnonymizationError error)
    : InvalidOperationException($"No se puede anonimizar al socio: {error}.")
{
    public MemberAnonymizationError Error { get; } = error;
}
