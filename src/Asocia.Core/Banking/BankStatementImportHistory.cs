namespace Asocia.Core.Banking;

// Una línea del historial de importaciones: fecha, quién la hizo, fichero,
// cuenta y totales. Ya proyectada (sin entidades ni seguimiento).
public sealed record BankStatementImportRow(
    DateTime ImportedAtUtc,
    string FileName,
    string? ImportedBy,
    string Account,
    int TotalRows,
    int NewRows,
    int DuplicateRows,
    int SkippedBeforeDate,
    int SkippedAfterDate);
