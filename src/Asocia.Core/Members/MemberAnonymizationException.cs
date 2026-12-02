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

    // La baja todavía no ha superado el plazo de conservación y no llega la
    // marca de que el exsocio ha pedido el borrado (derecho de supresión).
    RetentionNotElapsed,

    // El número de socio escrito para confirmar no coincide con el de la
    // ficha.
    NumberMismatch,
}

public sealed class MemberAnonymizationException(MemberAnonymizationError error)
    : InvalidOperationException($"No se puede anonimizar al socio: {error}.")
{
    public MemberAnonymizationError Error { get; } = error;
}
