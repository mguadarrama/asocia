namespace Asocia.Core.Banking;

public enum BankStatementErrorCode
{
    NotRecognized,
    MissingColumn,
    InvalidDate,
    InvalidAmount,
    EmptyStatement,
    Other,
}
