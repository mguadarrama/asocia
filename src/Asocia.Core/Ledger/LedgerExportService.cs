namespace Asocia.Core.Ledger;

// Caso de uso de la exportacion contable para la gestoria: todos los
// movimientos del banco y de la caja de un rango, con su socio y su cuota si
// la tienen, y el resumen por categoria. Las lecturas (un numero fijo de
// consultas) son de ILedgerExportQueryService; aqui se valida el rango y se
// prepara todo en memoria. El CSV lo escribe LedgerExportCsvExporter.
public sealed class LedgerExportService(ILedgerExportQueryService queries) : ILedgerExportService
{
    // Mas de dos anos no se exporta de golpe.
    public const int MaxYears = LedgerRules.ExportMaxYears;

    public async Task<LedgerExportResult> BuildAsync(
        DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        LedgerRules.ValidateExportRange(from, to);

        var data = await queries.LoadAsync(from, to, ct);
        var categoryById = data.Categories.ToDictionary(c => c.Id);

        var movements = new List<LedgerExportMovement>(data.BankRows.Count + data.CashRows.Count);

        foreach (var row in data.BankRows)
        {
            var payments = data.BankPayments.GetValueOrDefault(row.Id) ?? [];
            var category = CategoryOf(row.CategoryId, categoryById);
            var first = payments.Count > 0 ? payments[0] : null;

            movements.Add(new LedgerExportMovement(
                row.BookingDate,
                LedgerExportAccountKind.Bank,
                row.AccountName,
                LedgerRules.BankConcept(row.Movement, row.Details),
                row.Amount,
                DirectionOf(row.Amount),
                category?.Name,
                category?.Kind == LedgerCategoryKind.Transfer,
                first?.MemberNumber,
                first?.FullName,
                first?.NationalId,
                row.CategoryId is not null || payments.Count > 0,
                FeeReference(payments),
                data.BankDocumentNames.GetValueOrDefault(row.Id)));
        }

        foreach (var row in data.CashRows)
        {
            LedgerExportPaymentRow? payment = null;
            if (row.FeePaymentId is { } paymentId)
            {
                payment = data.CashPayments.GetValueOrDefault(paymentId);
            }

            var category = CategoryOf(row.CategoryId, categoryById);
            movements.Add(new LedgerExportMovement(
                row.Date,
                LedgerExportAccountKind.Cash,
                row.AccountName,
                row.Description,
                row.Amount,
                DirectionOf(row.Amount),
                category?.Name,
                category?.Kind == LedgerCategoryKind.Transfer,
                payment?.MemberNumber,
                payment?.FullName,
                payment?.NationalId,
                row.CategoryId is not null || payment is not null,
                payment is null ? null : FeeReference([payment]),
                data.CashDocumentNames.GetValueOrDefault(row.Id)));
        }

        var ordered = movements
            .OrderBy(m => m.Date)
            .ThenBy(m => m.AccountKind)
            .ThenBy(m => m.AccountName, StringComparer.Ordinal)
            .ThenBy(m => m.Concept, StringComparer.Ordinal)
            .ThenBy(m => m.Amount)
            .ToList();

        return new LedgerExportResult(from, to, ordered, BuildSummary(ordered));
    }

    // Totales del rango: por categoria, con las cuotas de socios y lo que
    // queda sin clasificar en su propio grupo, y los traspasos aparte.
    private static List<LedgerExportSummaryLine> BuildSummary(
        IReadOnlyList<LedgerExportMovement> movements)
    {
        var buckets = new Dictionary<SummaryKey, decimal>();

        foreach (var movement in movements)
        {
            var kind = movement.IsTransfer
                ? LedgerExportSummaryKind.Transfer
                : movement.Amount >= 0
                    ? LedgerExportSummaryKind.Income
                    : LedgerExportSummaryKind.Expense;

            var categoryKind = movement.IsTransfer
                ? LedgerExportCategoryKind.Category
                : movement.IsMemberFee
                    ? LedgerExportCategoryKind.MemberFees
                    : movement.CategoryName is not null
                        ? LedgerExportCategoryKind.Category
                        : LedgerExportCategoryKind.Unclassified;

            var key = new SummaryKey(
                categoryKind,
                categoryKind == LedgerExportCategoryKind.Category
                    ? movement.CategoryName
                    : null,
                kind);

            var amount = kind == LedgerExportSummaryKind.Transfer
                ? movement.Amount
                : Math.Abs(movement.Amount);

            buckets[key] = buckets.GetValueOrDefault(key) + amount;
        }

        return buckets
            .Where(pair => pair.Value != 0)
            .OrderBy(pair => pair.Key.Kind)
            .ThenByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key.CategoryKind)
            .ThenBy(pair => pair.Key.Name ?? "", StringComparer.Ordinal)
            .Select(pair => new LedgerExportSummaryLine(
                pair.Key.CategoryKind, pair.Key.Name, pair.Key.Kind, pair.Value))
            .ToList();
    }

    private static LedgerCategoryItem? CategoryOf(
        int? categoryId, IReadOnlyDictionary<int, LedgerCategoryItem> categories) =>
        categoryId is { } id && categories.TryGetValue(id, out var category)
            ? category
            : null;

    private static LedgerExportDirection DirectionOf(decimal amount) =>
        amount >= 0 ? LedgerExportDirection.Income : LedgerExportDirection.Expense;

    // Referencia del cobro de cuota: el pago y el concepto que paga. Un mismo
    // movimiento del banco puede pagar varios meses.
    private static string? FeeReference(IReadOnlyList<LedgerExportPaymentRow> payments) =>
        payments.Count == 0
            ? null
            : string.Join(", ", payments.Select(payment =>
                string.IsNullOrWhiteSpace(payment.Concept)
                    ? $"#{payment.PaymentId}"
                    : $"#{payment.PaymentId} {payment.Concept}"));

    private readonly record struct SummaryKey(
        LedgerExportCategoryKind CategoryKind,
        string? Name,
        LedgerExportSummaryKind Kind);
}
