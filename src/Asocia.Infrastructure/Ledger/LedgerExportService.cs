using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Exportacion contable para la gestoria: todos los movimientos del banco y de
// la caja de un rango, con su socio y su cuota si la tienen, y el resumen por
// categoria. Hace un numero fijo de consultas (categorias, movimientos,
// apuntes y los pagos de cuota) y el calculo se hace en memoria.
//
// Una caja desactivada sigue exportando sus apuntes: son historia contable.
public sealed class LedgerExportService(AsociaDbContext db) : ILedgerExportService
{
    // Mas de dos anos no se exporta de golpe.
    public const int MaxYears = 2;

    public async Task<LedgerExportResult> BuildAsync(
        DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        ValidateRange(from, to);

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .ToListAsync(ct);
        var categoryById = categories.ToDictionary(c => c.Id);

        var bankRows = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BookingDate >= from && t.BookingDate <= to)
            .Select(t => new
            {
                t.Id,
                t.BookingDate,
                t.Movement,
                t.Details,
                t.Amount,
                t.CategoryId,
                AccountName = t.BankAccount != null ? t.BankAccount.DisplayName : "",
            })
            .ToListAsync(ct);

        var cashRows = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to)
            .Select(e => new
            {
                e.Id,
                e.Date,
                e.Description,
                e.Amount,
                e.CategoryId,
                e.FeePaymentId,
                AccountName = e.CashAccount != null ? e.CashAccount.Name : "",
            })
            .ToListAsync(ct);

        var bankPayments = await LoadBankPaymentsAsync(
            [.. bankRows.Select(r => r.Id)], ct);
        var cashPayments = await LoadCashPaymentsAsync(
            [.. cashRows
                .Where(r => r.FeePaymentId.HasValue)
                .Select(r => r.FeePaymentId!.Value)
                .Distinct()], ct);

        var bankDocumentNames = await LoadDocumentNamesAsync(
            [.. bankRows.Select(r => r.Id)], cashEntries: false, ct);
        var cashDocumentNames = await LoadDocumentNamesAsync(
            [.. cashRows.Select(r => r.Id)], cashEntries: true, ct);

        var movements = new List<LedgerExportMovement>(bankRows.Count + cashRows.Count);

        foreach (var row in bankRows)
        {
            bankPayments.TryGetValue(row.Id, out var payments);
            payments ??= [];
            var category = CategoryOf(row.CategoryId, categoryById);
            var first = payments.Count > 0 ? payments[0] : null;

            movements.Add(new LedgerExportMovement(
                row.BookingDate,
                LedgerExportAccountKind.Bank,
                row.AccountName,
                BankConcept(row.Movement, row.Details),
                row.Amount,
                DirectionOf(row.Amount),
                category?.Name,
                category?.Kind == LedgerCategoryKind.Transfer,
                first?.MemberNumber,
                first?.FullName,
                first?.NationalId,
                row.CategoryId is not null || payments.Count > 0,
                FeeReference(payments),
                bankDocumentNames.GetValueOrDefault(row.Id)));
        }

        foreach (var row in cashRows)
        {
            PaymentRow? payment = null;
            if (row.FeePaymentId is { } paymentId)
            {
                cashPayments.TryGetValue(paymentId, out payment);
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
                cashDocumentNames.GetValueOrDefault(row.Id)));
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

    private async Task<Dictionary<int, List<PaymentRow>>> LoadBankPaymentsAsync(
        List<int> transactionIds, CancellationToken ct)
    {
        if (transactionIds.Count == 0)
        {
            return [];
        }

        var rows = await (
            from payment in db.FeePayments.AsNoTracking()
            join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
            join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
            where payment.BankTransactionId != null
                && transactionIds.Contains(payment.BankTransactionId.Value)
            orderby payment.Id
            select new
            {
                TransactionId = payment.BankTransactionId!.Value,
                payment.Id,
                charge.Concept,
                member.MemberNumber,
                member.FirstName,
                member.LastName,
                member.NationalId,
            })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.TransactionId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(r => new PaymentRow(
                        r.Id, r.Concept, r.MemberNumber, r.FirstName, r.LastName, r.NationalId))
                    .ToList());
    }

    // Nombres de los justificantes de cada movimiento. Una sola consulta para
    // todo el rango; varios justificantes van separados por coma.
    private async Task<Dictionary<int, string>> LoadDocumentNamesAsync(
        List<int> targetIds, bool cashEntries, CancellationToken ct)
    {
        if (targetIds.Count == 0)
        {
            return [];
        }

        var rows = cashEntries
            ? await db.SupportingDocuments
                .AsNoTracking()
                .Where(d => d.CashEntryId != null && targetIds.Contains(d.CashEntryId.Value))
                .OrderBy(d => d.Id)
                .Select(d => new DocumentNameRow(d.CashEntryId!.Value, d.OriginalFileName))
                .ToListAsync(ct)
            : await db.SupportingDocuments
                .AsNoTracking()
                .Where(d => d.BankTransactionId != null
                    && targetIds.Contains(d.BankTransactionId.Value))
                .OrderBy(d => d.Id)
                .Select(d => new DocumentNameRow(
                    d.BankTransactionId!.Value, d.OriginalFileName))
                .ToListAsync(ct);

        return rows
            .GroupBy(row => row.TargetId)
            .ToDictionary(
                group => group.Key,
                group => string.Join(", ", group.Select(row => row.FileName)));
    }

    private async Task<Dictionary<int, PaymentRow>> LoadCashPaymentsAsync(
        List<int> paymentIds, CancellationToken ct)
    {
        if (paymentIds.Count == 0)
        {
            return [];
        }

        var rows = await (
            from payment in db.FeePayments.AsNoTracking()
            join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
            join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
            where paymentIds.Contains(payment.Id)
            select new
            {
                payment.Id,
                charge.Concept,
                member.MemberNumber,
                member.FirstName,
                member.LastName,
                member.NationalId,
            })
            .ToListAsync(ct);

        return rows.ToDictionary(
            r => r.Id,
            r => new PaymentRow(
                r.Id, r.Concept, r.MemberNumber, r.FirstName, r.LastName, r.NationalId));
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

    private static void ValidateRange(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new LedgerExportException(
                LedgerExportErrorCode.InvalidRange,
                "The end date cannot be earlier than the start date.");
        }

        if (to > from.AddYears(MaxYears).AddDays(-1))
        {
            throw new LedgerExportException(
                LedgerExportErrorCode.RangeTooLong,
                $"The range cannot be longer than {MaxYears} years.");
        }
    }

    private static LedgerCategory? CategoryOf(
        int? categoryId, IReadOnlyDictionary<int, LedgerCategory> categories) =>
        categoryId is { } id && categories.TryGetValue(id, out var category)
            ? category
            : null;

    private static LedgerExportDirection DirectionOf(decimal amount) =>
        amount >= 0 ? LedgerExportDirection.Income : LedgerExportDirection.Expense;

    // El concepto del banco junta las dos columnas del extracto.
    private static string BankConcept(string movement, string details)
    {
        var first = movement.Trim();
        var second = details.Trim();

        if (first.Length == 0)
        {
            return second;
        }

        return second.Length == 0 ? first : $"{first} - {second}";
    }

    // Referencia del cobro de cuota: el pago y el concepto que paga. Un mismo
    // movimiento del banco puede pagar varios meses.
    private static string? FeeReference(IReadOnlyList<PaymentRow> payments) =>
        payments.Count == 0
            ? null
            : string.Join(", ", payments.Select(payment =>
                string.IsNullOrWhiteSpace(payment.Concept)
                    ? $"#{payment.PaymentId}"
                    : $"#{payment.PaymentId} {payment.Concept}"));

    private sealed record PaymentRow(
        int PaymentId,
        string Concept,
        int? MemberNumber,
        string FirstName,
        string LastName,
        string? NationalId)
    {
        public string FullName => $"{FirstName} {LastName}".Trim();
    }

    private readonly record struct SummaryKey(
        LedgerExportCategoryKind CategoryKind,
        string? Name,
        LedgerExportSummaryKind Kind);

    private sealed record DocumentNameRow(int TargetId, string FileName);
}
