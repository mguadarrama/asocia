using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Listado de movimientos de una cuenta: filtros, orden, totales y paginación.
// Las filas se cargan con un número fijo de consultas (pagos con socio y
// categorías de la página, nunca una por movimiento), igual que hacía la
// página: los tests de rendimiento cuentan las consultas.
public sealed class BankMovementService(AsociaDbContext db) : IBankMovementService
{
    public async Task<BankMovementPage> ListAsync(
        BankMovementQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var accounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .Select(a => new { a.Id, a.DisplayName, a.Iban })
            .ToListAsync(ct);

        var summaries = accounts
            .Select(a => new BankAccountSummary(a.Id, a.DisplayName, BankAccountDisplay.MaskIban(a.Iban)))
            .ToList();

        var accountId = query.AccountId ?? summaries.FirstOrDefault()?.Id;
        var kind = query.Kind is "income" or "expense" ? query.Kind : "all";
        var status = Enum.TryParse<BankTransactionStatus>(query.Status, out var parsedStatus)
            && Enum.IsDefined(parsedStatus)
                ? parsedStatus
                : (BankTransactionStatus?)null;
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var pageSize = Math.Max(1, query.PageSize);

        if (accountId is null)
        {
            return new BankMovementPage(
                summaries, null, kind, status, search, [], 1, 1, 0, 0m, 0m);
        }

        var filtered = db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == accountId);

        if (query.From is { } from)
        {
            filtered = filtered.Where(t => t.BookingDate >= from);
        }

        if (query.To is { } to)
        {
            filtered = filtered.Where(t => t.BookingDate <= to);
        }

        filtered = kind switch
        {
            "income" => filtered.Where(t => t.Amount > 0),
            "expense" => filtered.Where(t => t.Amount < 0),
            _ => filtered,
        };

        if (status is { } statusValue)
        {
            filtered = filtered.Where(t => t.Status == statusValue);
        }

        if (search is not null)
        {
            // También encuentra por alias o nombre del socio asignado y por
            // nombre de la categoría: son subconsultas, no una por fila.
            var text = search;
            filtered = filtered.Where(t =>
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

        var total = await filtered.CountAsync(ct);
        var pageCount = Math.Max(1, (total + pageSize - 1) / pageSize);
        var pageNumber = Math.Clamp(query.Page, 1, pageCount);

        // Los totales se agregan en SQL. La base guarda los importes en
        // céntimos, así que sumar en SQL nunca pierde precisión.
        var aggregates = await filtered
            .GroupBy(t => t.Amount > 0)
            .Select(group => new { IsIncome = group.Key, Sum = group.Sum(t => t.Amount) })
            .ToListAsync(ct);

        var totalIncomes = aggregates.Where(a => a.IsIncome).Sum(a => a.Sum);
        var totalExpenses = -aggregates.Where(a => !a.IsIncome).Sum(a => a.Sum);

        var transactions = await filtered
            .OrderByDescending(t => t.BookingDate)
            .ThenByDescending(t => t.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TransactionRow(
                t.Id,
                t.BookingDate,
                t.ValueDate,
                t.Movement,
                t.Details,
                t.Amount,
                t.Balance,
                t.Status,
                t.CategoryId))
            .ToListAsync(ct);

        var rows = await LoadRowsAsync(transactions, ct);

        return new BankMovementPage(
            summaries, accountId, kind, status, search, rows,
            pageNumber, pageCount, total, totalIncomes, totalExpenses);
    }

    // Tres consultas fijas para toda la página (pagos con socio, categorías y
    // el resto ya cargado): nunca una por movimiento.
    private async Task<List<BankMovementListItem>> LoadRowsAsync(
        List<TransactionRow> transactions, CancellationToken ct)
    {
        var ids = transactions.Select(t => t.Id).ToList();

        var paymentsByTransaction = await LoadPaymentsAsync(ids, ct);

        var categoryIds = transactions
            .Where(t => t.CategoryId.HasValue)
            .Select(t => t.CategoryId!.Value)
            .Distinct()
            .ToList();

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var documentCounts = await LoadDocumentCountsAsync(ids, ct);

        return transactions
            .Select(transaction =>
            {
                int? memberId = null;
                string? alias = null;
                string? memberName = null;
                IReadOnlyList<string> concepts = [];
                if (paymentsByTransaction.TryGetValue(transaction.Id, out var payments)
                    && payments.Count > 0)
                {
                    var first = payments[0];
                    memberId = first.MemberId;
                    alias = first.Alias;
                    memberName = first.FullName;
                    concepts = payments.Select(p => p.Concept).ToList();
                }

                string? categoryName = null;
                if (transaction.CategoryId is { } categoryId)
                {
                    categories.TryGetValue(categoryId, out categoryName);
                }

                return new BankMovementListItem(
                    transaction.Id,
                    transaction.BookingDate,
                    transaction.ValueDate,
                    transaction.Movement,
                    transaction.Details,
                    transaction.Amount,
                    transaction.Balance,
                    transaction.Status,
                    memberId,
                    alias,
                    memberName,
                    concepts,
                    transaction.CategoryId,
                    categoryName,
                    documentCounts.GetValueOrDefault(transaction.Id));
            })
            .ToList();
    }

    // Justificantes de la pagina: una sola consulta, no una por movimiento.
    private async Task<Dictionary<int, int>> LoadDocumentCountsAsync(
        IReadOnlyCollection<int> transactionIds, CancellationToken ct)
    {
        if (transactionIds.Count == 0)
        {
            return [];
        }

        return await db.SupportingDocuments
            .AsNoTracking()
            .Where(d => d.BankTransactionId != null
                && transactionIds.Contains(d.BankTransactionId.Value))
            .GroupBy(d => d.BankTransactionId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Id, row => row.Count, ct);
    }

    // Pagos de cuota de un conjunto de movimientos, con el socio y el
    // concepto de su deuda. Una sola consulta para toda la página.
    private async Task<Dictionary<int, List<PaymentRow>>> LoadPaymentsAsync(
        IReadOnlyCollection<int> transactionIds, CancellationToken ct)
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
            select new PaymentRow(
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

    // Columnas que necesita la tabla; se proyecta para no traer la entidad
    // (ni seguimiento) ni el IBAN de la cuenta.
    private sealed record TransactionRow(
        int Id,
        DateOnly BookingDate,
        DateOnly ValueDate,
        string Movement,
        string Details,
        decimal Amount,
        decimal? Balance,
        BankTransactionStatus Status,
        int? CategoryId);

    private sealed record PaymentRow(
        int TransactionId,
        int MemberId,
        string? Alias,
        string FirstName,
        string LastName,
        string Concept)
    {
        public string FullName => $"{FirstName} {LastName}".Trim();
    }
}
