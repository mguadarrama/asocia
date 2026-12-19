namespace Asocia.Core.Ledger;

// Un movimiento del banco del rango, sin preparar.
public sealed record LedgerExportBankRow(
    int Id,
    DateOnly BookingDate,
    string Movement,
    string Details,
    decimal Amount,
    int? CategoryId,
    string AccountName);

// Un apunte de caja del rango, sin preparar.
public sealed record LedgerExportCashRow(
    int Id,
    DateOnly Date,
    string Description,
    decimal Amount,
    int? CategoryId,
    int? FeePaymentId,
    string AccountName);

// Un pago de cuota con su concepto y el socio que lo paga.
public sealed record LedgerExportPaymentRow(
    int PaymentId,
    string Concept,
    int? MemberNumber,
    string FirstName,
    string LastName,
    string? NationalId)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

// Todo lo que lee la exportación de un rango, con un número fijo de
// consultas. El caso de uso LedgerExportService lo prepara en memoria.
public sealed record LedgerExportData(
    IReadOnlyList<LedgerCategoryItem> Categories,
    IReadOnlyList<LedgerExportBankRow> BankRows,
    IReadOnlyList<LedgerExportCashRow> CashRows,
    // Pagos de cuota de cada movimiento del banco, por Id del pago.
    IReadOnlyDictionary<int, IReadOnlyList<LedgerExportPaymentRow>> BankPayments,
    // Pago de cuota de cada apunte de caja, por Id del pago.
    IReadOnlyDictionary<int, LedgerExportPaymentRow> CashPayments,
    // Nombres de los justificantes de cada movimiento, separados por coma.
    IReadOnlyDictionary<int, string> BankDocumentNames,
    IReadOnlyDictionary<int, string> CashDocumentNames);

// Lecturas de la exportación contable (adaptador de lectura en
// Infrastructure). Una caja desactivada sigue exportando sus apuntes.
public interface ILedgerExportQueryService
{
    // from y to inclusivos. No valida el rango: lo hace el caso de uso.
    Task<LedgerExportData> LoadAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
}
