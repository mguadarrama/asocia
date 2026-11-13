using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Pages.Fees;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Web.Pages.Ledger;

// Texto de «Asignado a» de un movimiento del banco: el socio con los meses
// de cuota que cubre, o la categoria. Lo comparten el listado del banco y el
// estado de cuentas para que las dos pantallas digan lo mismo.
public static class MovementAssignment
{
    // Pagos de cuota de un conjunto de movimientos, con el socio y el
    // concepto de su deuda. Una sola consulta para toda la pagina.
    public static async Task<Dictionary<int, List<Payment>>> LoadPaymentsAsync(
        AsociaDbContext db,
        IReadOnlyCollection<int> transactionIds,
        CancellationToken ct = default)
    {
        if (transactionIds.Count == 0)
        {
            return [];
        }

        var payments = await (
            from payment in db.FeePayments.AsNoTracking()
            join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
            join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
            where payment.BankTransactionId != null
                && transactionIds.Contains(payment.BankTransactionId.Value)
            orderby payment.Id
            select new Payment(
                payment.BankTransactionId!.Value,
                charge.MemberId,
                member.Alias,
                member.FirstName,
                member.LastName,
                charge.Concept))
            .ToListAsync(ct);

        return payments
            .GroupBy(p => p.TransactionId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    public static string MemberLabel(string? alias, string fullName) =>
        string.IsNullOrWhiteSpace(alias) ? fullName : alias;

    // «marzo y abril 2027» cuando todo son meses; si no, los conceptos tal
    // como los enseña el resto de la app.
    public static string? CoverageLabel(
        IReadOnlyList<string> concepts, CultureInfo culture)
    {
        var clean = concepts
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct()
            .ToList();
        if (clean.Count == 0)
        {
            return null;
        }

        var months = new List<DateOnly>();
        foreach (var concept in clean)
        {
            if (RecurringFeeCalendar.TryParseConcept(concept, out var month))
            {
                months.Add(month);
            }
        }

        if (months.Count == clean.Count)
        {
            return MonthlyFeeLabel.JoinMonths(
                months.Distinct().OrderBy(m => m).ToList(), culture);
        }

        return string.Join(", ", clean.Select(c => MonthlyFeeLabel.ForCharge(c, culture)));
    }

    public sealed record Payment(
        int TransactionId,
        int MemberId,
        string? Alias,
        string FirstName,
        string LastName,
        string Concept);
}
