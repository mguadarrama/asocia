namespace Asocia.Core.Members;

// Codigos de regla del registro de socios. Cada codigo tiene su mensaje
// en los .resx del modulo; el servicio devuelve codigos, las paginas
// los traducen. Asi las reglas se prueban sin interfaz.
public enum MemberRuleCode
{
    Required,
    TooLong,
    InvalidEmail,
    EmailRequired,
    EmailTaken,
    EmailBelongsToSystemAccount,

    // El email es la llave del login: solo un cargo de la Junta (Treasurer,
    // Secretary, President o Admin) puede cambiarlo en una ficha que tiene
    // algun cargo.
    EmailRequiresBoard,
    NumberTaken,
    NumberOutOfRange,
    InvalidNumber,
    InvalidDate,
    DuplicateInFile,
    AlreadyExists,
    JoinedInFuture,
    LeftInFuture,
    LeftBeforeJoined,

    // Cuota mensual del socio: el tipo tiene que ser mensual y estar activo,
    // y el importe propio, si lo hay, positivo y con dos decimales como mucho.
    RecurringFeeTypeInvalid,
    RecurringFeeAmountPositive,
    RecurringFeeAmountDecimals,
    LeaveReasonRequired,
    AlreadyLeft,
    AlreadyActive,
    LastActiveAdmin,
    InvalidHeaders,
    EmptyFile,
    Anonymized,

    // Una cuenta tecnica no es un socio: no pasa por el registro (ni alta,
    // ni baja, ni reingreso). Se gestiona en Ajustes -> Roles.
    SystemAccount,
}
