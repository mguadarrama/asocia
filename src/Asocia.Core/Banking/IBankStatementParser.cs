namespace Asocia.Core.Banking;

public interface IBankStatementParser
{
    string Key { get; }

    string DisplayName { get; }

    // Debe dejar el stream en la posicion 0.
    bool CanParse(string fileName, Stream content);

    // Transactions va en el orden del fichero.
    ParsedStatement Parse(Stream content);
}

public sealed record ParsedStatement(string? AccountIban, IReadOnlyList<ParsedTransaction> Transactions);

public sealed record ParsedTransaction(
    int RowNumber,
    DateOnly BookingDate,
    DateOnly ValueDate,
    string Movement,
    string Details,
    decimal Amount,
    decimal? Balance);

public sealed class BankStatementFormatException : Exception
{
    public BankStatementErrorCode ErrorCode { get; }

    public int? RowNumber { get; }

    public BankStatementFormatException(string message, int? rowNumber = null)
        : base(message)
    {
        ErrorCode = BankStatementErrorCode.Other;
        RowNumber = rowNumber;
    }

    public BankStatementFormatException(BankStatementErrorCode code, string message, int? rowNumber = null)
        : base(message)
    {
        ErrorCode = code;
        RowNumber = rowNumber;
    }
}
