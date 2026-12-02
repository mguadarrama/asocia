using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de la cola de clasificar y de los movimientos ya clasificados.
// La pagina solo pinta lo que devuelve este servicio; los filtros, el orden,
// la paginacion y los totales viven aqui.
public sealed class LedgerMovementQueryService(
    AsociaDbContext db,
    ICategorizationService categorization,
    TimeProvider time) : ILedgerMovementQueryService
{
    public const int PageSize = 25;

    public async Task<ClassificationQueue> GetClassificationQueueAsync(
        ClassificationQueueQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var kind = NormalizeKind(query.Kind);
        var accounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .Select(a => new BankAccountOption(a.Id, a.DisplayName))
            .ToListAsync(ct);
        var accountId = query.AccountId ?? accounts.FirstOrDefault()?.Id;
        if (accountId is null)
        {
            return new ClassificationQueue(accounts, null, kind, 1, 1, 0, 0, []);
        }

        var rules = await db.CategoryRules
            .Include(r => r.Category)
            .AsNoTracking()
            .ToListAsync(ct);
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

        // Lo que se puede clasificar: gastos sin revisar e ingresos que el
        // tesorero ya marco como «No es cuota».
        var pending = PendingQuery()
            .Where(t => t.BankAccountId == accountId);
        if (kind == "expense")
        {
            pending = pending.Where(t => t.Amount < 0);
        }
        else if (kind == "income")
        {
            pending = pending.Where(t => t.Amount > 0);
        }

        var totalPending = await pending.CountAsync(ct);
        var pageCount = Math.Max(1, (totalPending + PageSize - 1) / PageSize);
        var pageNumber = Math.Min(Math.Max(1, query.PageNumber ?? 1), pageCount);

        var transactions = await pending
            .AsNoTracking()
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .Skip((pageNumber - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        var cards = transactions
            .Select(t => BuildCard(t, rules, categories))
            .ToList();

        // Pendientes con sugerencia en toda la instalacion: es lo que
        // clasifica «Aplicar todas las sugerencias».
        var allPending = await PendingQuery().AsNoTracking().ToListAsync(ct);
        var suggestedCount = allPending.Count(t => categorization.Suggest(t, rules) is not null);

        return new ClassificationQueue(
            accounts, accountId, kind, pageNumber, pageCount, totalPending, suggestedCount, cards);
    }

    public async Task<ClassifiedMovements> GetClassifiedAsync(
        int? year, int? categoryId, CancellationToken ct = default)
    {
        var categories = await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

        var dates = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null)
            .Select(t => t.BookingDate)
            .ToListAsync(ct);
        var currentYear = time.GetUtcNow().Year;
        var years = dates
            .Select(d => d.Year)
            .Append(currentYear)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();
        var selectedYear = year is >= 1 and <= 9999 ? year.Value : currentYear;

        var start = new DateOnly(selectedYear, 1, 1);
        var end = new DateOnly(selectedYear, 12, 31);

        var query = db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null && t.BookingDate >= start && t.BookingDate <= end);
        if (categoryId is not null)
        {
            query = query.Where(t => t.CategoryId == categoryId);
        }

        var transactions = await query
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        var byId = categories.ToDictionary(c => c.Id);
        var rows = transactions
            .Select(t => BuildRow(t, byId, categories))
            .ToList();

        // Los totales son del ano completo: el filtro por categoria solo
        // afecta a la tabla de movimientos, no al resumen.
        var data = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.CategoryId != null && t.BookingDate >= start && t.BookingDate <= end)
            .Select(t => new { CategoryId = t.CategoryId!.Value, t.Amount })
            .ToListAsync(ct);

        var totals = data
            .GroupBy(t => t.CategoryId)
            .Select(g =>
            {
                var expenses = g.Where(t => t.Amount < 0).Sum(t => -t.Amount);
                var incomes = g.Where(t => t.Amount > 0).Sum(t => t.Amount);
                var name = byId.TryGetValue(g.Key, out var category) ? category.Name : "";
                return new MovementCategoryTotal(name, expenses, incomes);
            })
            .OrderBy(t => t.CategoryName)
            .ToList();

        return new ClassifiedMovements(
            years,
            selectedYear,
            categoryId,
            categories,
            rows,
            totals,
            totals.Sum(t => t.Expenses),
            totals.Sum(t => t.Incomes));
    }

    private IQueryable<BankTransaction> PendingQuery() =>
        db.BankTransactions.Where(t =>
            (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
            || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee));

    private ClassificationCard BuildCard(
        BankTransaction transaction,
        IReadOnlyList<CategoryRule> rules,
        IReadOnlyList<LedgerCategoryItem> categories)
    {
        var kind = transaction.Amount < 0 ? LedgerCategoryKind.Expense : LedgerCategoryKind.Income;
        var options = categories
            .Where(c => c.Kind == kind || c.Kind == LedgerCategoryKind.Transfer)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToList();

        var suggested = categorization.Suggest(transaction, rules);
        return new ClassificationCard(
            BankMovementItem.From(transaction),
            suggested is null ? null : LedgerCategoryItem.From(suggested),
            options);
    }

    private static ClassifiedMovementRow BuildRow(
        BankTransaction transaction,
        Dictionary<int, LedgerCategoryItem> byId,
        IReadOnlyList<LedgerCategoryItem> categories)
    {
        LedgerCategoryItem? category = null;
        if (transaction.CategoryId is { } id)
        {
            byId.TryGetValue(id, out category);
        }

        var kind = transaction.Amount < 0 ? LedgerCategoryKind.Expense : LedgerCategoryKind.Income;
        var options = categories
            .Where(c => (c.Kind == kind || c.Kind == LedgerCategoryKind.Transfer)
                && (c.IsActive || c.Id == transaction.CategoryId))
            .ToList();
        return new ClassifiedMovementRow(BankMovementItem.From(transaction), category, options);
    }

    private static string NormalizeKind(string? kind) =>
        kind is "expense" or "income" ? kind : "all";
}
