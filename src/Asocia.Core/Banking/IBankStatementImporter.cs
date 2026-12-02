namespace Asocia.Core.Banking;

public enum BankStatementImportOutcome
{
    Imported,
    AlreadyImported,
    FormatError,
    AccountRequired,
    InvalidDateRange,
}

public sealed record BankStatementImportResult(
    BankStatementImportOutcome Outcome,
    BankAccount? Account = null,
    BankStatementImport? Import = null,
    int NewRows = 0,
    int DuplicateRows = 0,
    int SkippedBeforeDate = 0,
    int? BalanceWarningRow = null,
    BankStatementErrorCode? ErrorCode = null,
    int? ErrorRow = null,
    int SkippedAfterDate = 0);

// Guarda los movimientos de un extracto sin duplicados (tarea 031).
// El parser lo elige la implementacion con IBankStatementParser.CanParse.
// Con fromDate y toDate (tareas 039 y 046) solo se importan los movimientos
// dentro del rango, ambos extremos incluidos: los de fuera no se guardan, no
// cuentan como duplicados y no se guarda su huella, asi que una importacion
// posterior sin fecha si los traeria.
public interface IBankStatementImporter
{
    // content se lee desde su posicion actual; no se cierra. Si el fichero no
    // trae IBAN, se usa selectedBankAccountId. importedByMemberId es quien
    // sube el fichero (puede ser null en contextos sin socio autenticado).
    // Si fromDate es posterior a toDate no se importa nada y el resultado es
    // InvalidDateRange.
    Task<BankStatementImportResult> ImportAsync(
        Stream content,
        string fileName,
        int? selectedBankAccountId,
        int? importedByMemberId,
        CancellationToken cancellationToken = default,
        DateOnly? fromDate = null,
        DateOnly? toDate = null);

    // Historial de importaciones de todas las cuentas, de la más reciente a
    // la más antigua, ya proyectado para la tabla.
    Task<IReadOnlyList<BankStatementImportRow>> ListImportsAsync(
        CancellationToken cancellationToken = default);
}
