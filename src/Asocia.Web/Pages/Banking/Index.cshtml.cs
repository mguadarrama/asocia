using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Lista de movimientos de una cuenta, con filtros, totales y paginación.
// Cada fila dice a qué socio, categoría o estado está asignada, cargando
// socios, meses y categorías con un número fijo de consultas por página.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(AsociaDbContext db, IStringLocalizer<BankingText> localizer) : PageModel
{
    public const int PageSize = 100;

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public string? From { get; private set; }

    public string? To { get; private set; }

    public string Kind { get; private set; } = "all";

    public string? Status { get; private set; }

    public string? Query { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    public List<MovementRow> Rows { get; private set; } = [];

    // Totales de todos los movimientos filtrados (no solo de la página).
    // Los gastos se muestran en positivo; el saldo es ingresos menos gastos.
    public decimal TotalIncomes { get; private set; }

    public decimal TotalExpenses { get; private set; }

    public decimal TotalBalance => TotalIncomes - TotalExpenses;

    // Las fechas solo cuentan como filtro activo si se pueden leer.
    public bool DatesFiltered =>
        DateText.TryParse(From, out _) || DateText.TryParse(To, out _);

    public bool HasFilters =>
        DatesFiltered || Kind != "all" || Status is not null || Query is not null;

    public async Task OnGetAsync(
        int? accountId,
        string? from,
        string? to,
        string? kind,
        string? status,
        string? q,
        [FromQuery(Name = "page")] int? page,
        CancellationToken cancellationToken)
    {
        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(cancellationToken);

        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;
        // El campo visible siempre muestra dd/mm/aaaa; en la URL el valor
        // normalizado tambien lo entiende el binder.
        From = NormalizeDate(from);
        To = NormalizeDate(to);
        Kind = kind is "income" or "expense" ? kind : "all";
        Status = Enum.TryParse<BankTransactionStatus>(status, out var parsedStatus)
            && Enum.IsDefined(parsedStatus)
                ? parsedStatus.ToString()
                : null;
        Query = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        PageNumber = Math.Max(1, page ?? 1);

        if (AccountId is null)
        {
            return;
        }

        var query = db.BankTransactions.AsNoTracking().Where(t => t.BankAccountId == AccountId);

        if (DateText.TryParse(From, out var fromDate))
        {
            query = query.Where(t => t.BookingDate >= fromDate);
        }

        if (DateText.TryParse(To, out var toDate))
        {
            query = query.Where(t => t.BookingDate <= toDate);
        }

        query = Kind switch
        {
            "income" => query.Where(t => t.Amount > 0),
            "expense" => query.Where(t => t.Amount < 0),
            _ => query,
        };

        if (Status is not null)
        {
            var statusValue = Enum.Parse<BankTransactionStatus>(Status);
            query = query.Where(t => t.Status == statusValue);
        }

        if (Query is not null)
        {
            // También encuentra por alias o nombre del socio asignado y por
            // nombre de la categoría: son subconsultas, no una por fila.
            var text = Query;
            query = query.Where(t =>
                t.Movement.Contains(text)
                || t.Details.Contains(text)
                || db.FeePayments.Any(p =>
                    p.BankTransactionId == t.Id
                    && p.FeeCharge != null
                    && p.FeeCharge.Member != null
                    && ((p.FeeCharge.Member.Alias != null && p.FeeCharge.Member.Alias.Contains(text))
                        || p.FeeCharge.Member.FirstName.Contains(text)
                        || p.FeeCharge.Member.LastName.Contains(text)))
                || db.LedgerCategories.Any(c => c.Id == t.CategoryId && c.Name.Contains(text)));
        }

        var total = await query.CountAsync(cancellationToken);
        PageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
        PageNumber = Math.Min(PageNumber, PageCount);

        await LoadTotalsAsync(query, cancellationToken);

        var transactions = await query
            .OrderByDescending(t => t.BookingDate)
            .ThenByDescending(t => t.Id)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        await LoadRowsAsync(transactions, cancellationToken);
    }

    // Si la fecha se entiende, se guarda siempre como dd/mm/aaaa; si no, se
    // conserva lo escrito para que la persona pueda corregirlo.
    private static string? NormalizeDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateText.TryParse(value, out var date)
                ? DateText.Format(date)
                : value.Trim();

    // Los totales se agregan en SQL. La base guarda los importes en céntimos,
    // así que sumar en SQL nunca pierde precisión.
    private async Task LoadTotalsAsync(
        IQueryable<BankTransaction> query, CancellationToken cancellationToken)
    {
        var aggregates = await query
            .GroupBy(t => t.Amount > 0)
            .Select(group => new { IsIncome = group.Key, Sum = group.Sum(t => t.Amount) })
            .ToListAsync(cancellationToken);

        TotalIncomes = aggregates.Where(a => a.IsIncome).Sum(a => a.Sum);
        TotalExpenses = -aggregates.Where(a => !a.IsIncome).Sum(a => a.Sum);
    }

    // Tres consultas fijas para toda la página (pagos con socio, categorías y
    // el resto ya cargado): nunca una por movimiento.
    private async Task LoadRowsAsync(
        List<BankTransaction> transactions, CancellationToken cancellationToken)
    {
        var ids = transactions.Select(t => t.Id).ToList();

        var payments = await (
            from payment in db.FeePayments.AsNoTracking()
            join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
            join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
            where payment.BankTransactionId != null && ids.Contains(payment.BankTransactionId.Value)
            orderby payment.Id
            select new PaymentRow(
                payment.BankTransactionId!.Value,
                charge.MemberId,
                member.Alias,
                member.FirstName,
                member.LastName,
                charge.Concept))
            .ToListAsync(cancellationToken);

        var paymentsByTransaction = payments
            .GroupBy(p => p.TransactionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var categoryIds = transactions
            .Where(t => t.CategoryId.HasValue)
            .Select(t => t.CategoryId!.Value)
            .Distinct()
            .ToList();

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var culture = CultureInfo.CurrentCulture;
        Rows = transactions
            .Select(transaction =>
            {
                AssignedMember? member = null;
                string? coverage = null;
                if (paymentsByTransaction.TryGetValue(transaction.Id, out var transactionPayments)
                    && transactionPayments.Count > 0)
                {
                    var first = transactionPayments[0];
                    member = new AssignedMember(
                        first.MemberId,
                        first.Alias,
                        $"{first.FirstName} {first.LastName}".Trim());
                    coverage = CoverageLabel(
                        transactionPayments.Select(p => p.Concept).ToList(), culture);
                }

                LedgerCategory? category = null;
                if (transaction.CategoryId is { } categoryId)
                {
                    categories.TryGetValue(categoryId, out category);
                }

                return new MovementRow(transaction, member, coverage, category);
            })
            .ToList();
    }

    // «marzo y abril 2026» cuando todo son meses; si no, los conceptos tal
    // como los enseña el resto de la app.
    private static string? CoverageLabel(IReadOnlyList<string> concepts, CultureInfo culture)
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

    public sealed record AssignedMember(int MemberId, string? Alias, string FullName);

    public sealed record MovementRow(
        BankTransaction Transaction,
        AssignedMember? Member,
        string? Coverage,
        LedgerCategory? Category);

    private sealed record PaymentRow(
        int TransactionId,
        int MemberId,
        string? Alias,
        string FirstName,
        string LastName,
        string Concept);
}
