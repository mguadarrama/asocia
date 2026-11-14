namespace Asocia.Core.Members;

// Motivos por los que no se puede crear, desactivar, borrar o convertir una
// cuenta técnica. El servicio devuelve códigos y cada página los traduce:
// nunca se guardan ni se muestran textos de interfaz.
public enum SystemAccountError
{
    None,
    NotFound,
    NotSystemAccount,
    NameRequired,
    NameTooLong,
    EmailRequired,
    InvalidEmail,
    EmailTaken,
    OwnAccount,
    LastAdmin,
    HasLinkedData,
    NotAdmin,
    AlreadySystemAccount,

    // No se puede convertir: al socio le quedan cuotas, pagos o apuntes.
    MemberHasData,
}
