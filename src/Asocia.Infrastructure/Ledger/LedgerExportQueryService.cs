using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de la exportación contable para la gestoría: categorías,
// movimientos del banco y de la caja del rango, sus pagos de cuota con el
// socio y los nombres de sus justificantes. Un número fijo de consultas; el
// caso de uso LedgerExportService lo prepara en memoria.
//
// Una caja desactivada sigue exportando sus apuntes: son historia contable.
public sealed class LedgerExportQueryService(AsociaDbContext db) : ILedgerExportQueryService
{
    public async Task<LedgerExportData> LoadAsync(
        DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .ToListAsync(ct);

        var bankRows = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BookingDate >= from && t.BookingDate <= to)
            .Select(t => new LedgerExportBankRow(
                t.Id,
                t.BookingDate,
                t.Movement,
                t.Details,
                t.Amount,
                t.CategoryId,
                t.BankAccount != null ? t.BankAccount.DisplayName : ""))
            .ToListAsync(ct);

        var cashRows = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.Date >= from && e.Date <= to)
            .Select(e => new LedgerExportCashRow(
                e.Id,
                e.Date,
                e.Description,
                e.Amount,
                e.CategoryId,
                e.FeePaymentId,
                e.CashAccount != null ? e.CashAccount.Name : ""))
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

        return new LedgerExportData(
            [.. categories.Select(LedgerCategoryItem.From)],
            bankRows,
            cashRows,
            bankPayments,
            cashPayments,
            bankDocumentNames,
            cashDocumentNames);
    }

    private async Task<Dictionary<int, IReadOnlyList<LedgerExportPaymentRow>>> LoadBankPaymentsAsync(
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
                group => (IReadOnlyList<LedgerExportPaymentRow>)group
                    .Select(r => new LedgerExportPaymentRow(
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

    private async Task<Dictionary<int, LedgerExportPaymentRow>> LoadCashPaymentsAsync(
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
            r => new LedgerExportPaymentRow(
                r.Id, r.Concept, r.MemberNumber, r.FirstName, r.LastName, r.NationalId));
    }

    private sealed record DocumentNameRow(int TargetId, string FileName);
}
