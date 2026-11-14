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
    NumberTaken,
    NumberOutOfRange,
    InvalidNumber,
    InvalidDate,
    DuplicateInFile,
    AlreadyExists,
    JoinedInFuture,
    BirthNotInPast,
    LeftInFuture,
    LeftBeforeJoined,
    LeaveReasonRequired,
    AlreadyLeft,
    AlreadyActive,
    LastActiveAdmin,
    InvalidHeaders,
    EmptyFile,
    Anonymized,
}
