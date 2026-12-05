namespace Asocia.Core.Ledger;

// De donde sale el movimiento: del banco o de una caja de efectivo.
public enum LedgerExportAccountKind
{
    Bank,
    Cash,
}

// Signo del movimiento. El importe se guarda con signo (positivo ingreso,
// negativo gasto); esta direccion es la que lee una persona.
public enum LedgerExportDirection
{
    Income,
    Expense,
}

// Un movimiento del banco o de la caja, ya preparado para el libro diario que
// se manda a la gestoria. No es una entidad de EF.
public sealed record LedgerExportMovement(
    DateOnly Date,
    LedgerExportAccountKind AccountKind,
    string AccountName,
    string Concept,
    decimal Amount,
    LedgerExportDirection Direction,
    string? CategoryName,
    bool IsTransfer,
    int? MemberNumber,
    string? MemberName,
    string? NationalId,
    bool IsClassified,
    string? FeePaymentReference,
    string? SupportingDocumentName = null)
{
    // Una cuota cobrada no lleva categoria: el socio y el cobro la explican.
    public bool IsMemberFee => FeePaymentReference is not null;
}

// Grupo del resumen. Las cuotas y lo que falta por clasificar no son
// categorias de la base de datos, pero la gestoria tiene que verlos.
public enum LedgerExportCategoryKind
{
    Category,
    MemberFees,
    Unclassified,
}

// En el resumen, los traspasos no son ni ingreso ni gasto: van aparte.
public enum LedgerExportSummaryKind
{
    Income,
    Expense,
    Transfer,
}

// Total de una categoria (o de cuotas o sin clasificar) en el periodo.
// Importe positivo; en un traspaso, con su signo.
public sealed record LedgerExportSummaryLine(
    LedgerExportCategoryKind CategoryKind,
    string? CategoryName,
    LedgerExportSummaryKind Kind,
    decimal Amount);

// Todo lo que necesita la exportacion: los movimientos y su resumen por
// categoria, del mismo rango. El idioma de las cabeceras lo pone quien llama.
public sealed record LedgerExportResult(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<LedgerExportMovement> Movements,
    IReadOnlyList<LedgerExportSummaryLine> Summary);

// Exportacion contable para la gestoria. Los dos CSV (libro diario y resumen)
// salen de la misma foto y del mismo rango.
public interface ILedgerExportService
{
    // from y to son inclusivos. Lanza LedgerExportException (InvalidRange o
    // RangeTooLong) si el rango no vale.
    Task<LedgerExportResult> BuildAsync(
        DateOnly from, DateOnly to, CancellationToken ct = default);
}
