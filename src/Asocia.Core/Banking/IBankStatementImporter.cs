namespace Asocia.Core.Banking;

public enum BankStatementImportOutcome
{
    Imported,
    AlreadyImported,
    FormatError,
    AccountRequired,
}

public sealed record BankStatementImportResult(
    BankStatementImportOutcome Outcome,
    BankAccount? Account = null,
    BankStatementImport? Import = null,
    int NewRows = 0,
    int DuplicateRows = 0,
    int? BalanceWarningRow = null,
    BankStatementErrorCode? ErrorCode = null,
    int? ErrorRow = null);

// Guarda los movimientos de un extracto sin duplicados (tarea 031).
// El parser lo elige la implementacion con IBankStatementParser.CanParse.
public interface IBankStatementImporter
{
    // content se lee desde su posicion actual; no se cierra. Si el fichero no
    // trae IBAN, se usa selectedBankAccountId. importedByMemberId es quien
    // sube el fichero (puede ser null en contextos sin socio autenticado).
    Task<BankStatementImportResult> ImportAsync(
        Stream content,
        string fileName,
        int? selectedBankAccountId,
        int? importedByMemberId,
        CancellationToken cancellationToken = default);
}
