using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de la pagina de caja: saldo actual, filas con saldo acumulado,
// meses del filtro, totales y buscador de socios para el cobro de cuota.
// Todo se calcula aqui para que la API use exactamente lo mismo que la
// pagina Razor.
public sealed class CashBookQueryService(
    AsociaDbContext db,
    IRecurringFeeService recurring,
    IAssociationClock clock) : ICashBookQueryService
{
    public async Task<CashBookPage> GetPageAsync(
        CashBookQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // «Hoy» es la fecha de la asociacion (zona horaria configurada), no
        // la UTC: a las 22:30 UTC del 30 de junio en Madrid ya es 1 de julio.
        var today = await clock.TodayAsync(ct);

        var accounts = await db.CashAccounts
            .AsNoTracking()
            .OrderByDescending(a => a.IsActive)
            .ThenBy(a => a.Name)
            .Select(a => new CashAccountOption(a.Id, a.Name, a.IsActive, a.OpeningBalance))
            .ToListAsync(ct);

        var categories = await LoadCategoriesAsync(ct);

        var account = ResolveAccount(accounts, query.CashAccountId);
        if (account is null)
        {
            return new CashBookPage(today, accounts, null, categories, [], [], 0, 0, 0);
        }

        var entries = await GetEntriesAsync(account.Id, ct);

        // Nombres de los socios de los cobros de cuota: una sola consulta.
        var paymentIds = entries
            .Where(e => e.FeePaymentId.HasValue)
            .Select(e => e.FeePaymentId!.Value)
            .ToList();
        var memberNames = await LoadMemberNamesAsync(paymentIds, ct);

        // Justificantes de los apuntes: una sola consulta.
        var entryIds = entries.Select(e => e.Id).ToList();
        var documentCounts = entryIds.Count == 0
            ? new Dictionary<int, int>()
            : await db.SupportingDocuments
                .AsNoTracking()
                .Where(d => d.CashEntryId != null && entryIds.Contains(d.CashEntryId.Value))
                .GroupBy(d => d.CashEntryId!.Value)
                .Select(group => new { Id = group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.Id, row => row.Count, ct);

        var byId = categories.ToDictionary(c => c.Id);
        var running = account.OpeningBalance;
        var all = new List<CashEntryRow>(entries.Count);
        foreach (var entry in entries)
        {
            running += entry.Amount;
            LedgerCategoryItem? category = null;
            if (entry.CategoryId is { } categoryId)
            {
                byId.TryGetValue(categoryId, out category);
            }

            string? memberName = null;
            if (entry.FeePaymentId is { } paymentId)
            {
                memberNames.TryGetValue(paymentId, out memberName);
            }

            all.Add(new CashEntryRow(
                CashEntryItem.From(entry),
                running,
                category,
                memberName,
                documentCounts.GetValueOrDefault(entry.Id)));
        }

        // Meses que ofrece el filtro: los que tienen apuntes y el actual.
        var months = entries
            .Select(e => new DateOnly(e.Date.Year, e.Date.Month, 1))
            .Append(new DateOnly(today.Year, today.Month, 1))
            .Distinct()
            .OrderByDescending(m => m)
            .ToList();

        var (fromDate, toDate) = ResolveDates(query);
        var filtered = all
            .Where(r => fromDate is null || r.Entry.Date >= fromDate)
            .Where(r => toDate is null || r.Entry.Date <= toDate)
            .Where(r => query.CategoryId is null || r.Entry.CategoryId == query.CategoryId)
            .ToList();

        var totalIncomes = filtered.Where(r => r.Entry.Amount > 0).Sum(r => r.Entry.Amount);
        var totalExpenses = -filtered.Where(r => r.Entry.Amount < 0).Sum(r => r.Entry.Amount);

        // Mas reciente arriba, como el resto de listados; el saldo de cada
        // fila se calculo de mas antiguo a mas nuevo.
        filtered.Reverse();

        return new CashBookPage(
            today,
            accounts,
            account.Id,
            categories,
            months,
            filtered,
            running,
            totalIncomes,
            totalExpenses);
    }

    public async Task<CashEntryEdit?> GetEntryAsync(
        int entryId, CancellationToken ct = default)
    {
        var entry = await db.CashEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == entryId, ct);
        if (entry is null)
        {
            return null;
        }

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

        return new CashEntryEdit(CashEntryItem.From(entry), categories);
    }

    public async Task<IReadOnlyList<CashFeeMember>> SearchFeeMembersAsync(
        string? query, DateOnly today, CancellationToken ct = default)
    {
        var clean = (query ?? "").Trim();
        if (clean.Length == 0)
        {
            return [];
        }

        // El cobro en efectivo es de socios: las cuentas tecnicas no salen.
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .OrderBy(m => m.MemberNumber)
            .ToListAsync(ct);

        var numeric = int.TryParse(clean, out var number);
        var found = members
            .Where(m =>
                (numeric && m.MemberNumber == number)
                || m.FirstName.Contains(clean, StringComparison.OrdinalIgnoreCase)
                || m.LastName.Contains(clean, StringComparison.OrdinalIgnoreCase)
                || (m.Alias is not null && m.Alias.Contains(clean, StringComparison.OrdinalIgnoreCase)))
            .Take(8)
            .ToList();

        var result = new List<CashFeeMember>(found.Count);
        foreach (var member in found)
        {
            result.Add(await BuildFeeMemberAsync(member, today, ct));
        }

        return result;
    }

    public async Task<decimal> GetBalanceAsync(
        int cashAccountId, DateOnly date, CancellationToken ct = default)
    {
        var account = await db.CashAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == cashAccountId, ct)
            ?? throw new KeyNotFoundException($"No existe la caja {cashAccountId}.");

        var entries = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccountId == cashAccountId && e.Date <= date)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0;

        return account.OpeningBalance + entries;
    }

    public async Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default)
    {
        var opening = await db.CashAccounts
            .AsNoTracking()
            .Where(a => a.IsActive)
            .SumAsync(a => (decimal?)a.OpeningBalance, ct) ?? 0;

        var entries = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccount != null && e.CashAccount.IsActive && e.Date <= date)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0;

        return opening + entries;
    }

    public async Task<IReadOnlyList<CashEntry>> GetEntriesAsync(
        int cashAccountId, CancellationToken ct = default) =>
        await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccountId == cashAccountId)
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

    private async Task<List<LedgerCategoryItem>> LoadCategoriesAsync(CancellationToken ct) =>
        await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new LedgerCategoryItem(
                c.Id, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(ct);

    // Si la caja pedida no existe, se usa la primera activa (o la primera
    // que haya) en vez de romper la pagina.
    private static CashAccountOption? ResolveAccount(
        IReadOnlyList<CashAccountOption> accounts, int? requestedId)
    {
        if (requestedId is { } id)
        {
            var requested = accounts.FirstOrDefault(a => a.Id == id);
            if (requested is not null)
            {
                return requested;
            }
        }

        return accounts.FirstOrDefault(a => a.IsActive) ?? accounts.FirstOrDefault();
    }

    private async Task<Dictionary<int, string?>> LoadMemberNamesAsync(
        IReadOnlyList<int> paymentIds, CancellationToken ct)
    {
        var memberNames = new Dictionary<int, string?>();
        if (paymentIds.Count == 0)
        {
            return memberNames;
        }

        var rows = await (
            from payment in db.FeePayments.AsNoTracking()
            join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
            join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
            where paymentIds.Contains(payment.Id)
            select new { PaymentId = payment.Id, member.Alias, member.FirstName, member.LastName })
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            memberNames[row.PaymentId] = string.IsNullOrWhiteSpace(row.Alias)
                ? $"{row.FirstName} {row.LastName}".Trim()
                : row.Alias;
        }

        return memberNames;
    }

    private static (DateOnly? From, DateOnly? To) ResolveDates(CashBookQuery query)
    {
        if (query.Month is { } month)
        {
            return (
                RecurringFeeCalendar.FirstOfMonth(month),
                RecurringFeeCalendar.FirstOfMonth(month).AddMonths(1).AddDays(-1));
        }

        return (query.From, query.To);
    }

    private async Task<CashFeeMember> BuildFeeMemberAsync(
        Member member, DateOnly today, CancellationToken ct)
    {
        var name = $"{member.FirstName} {member.LastName}".Trim();
        try
        {
            var options = await recurring.GetMonthOptionsAsync(member.Id, today, ct: ct);
            var suggested = options.FirstOrDefault(o => o.Pending > 0)?.PeriodStart;
            var months = options
                .Select(o => new CashFeeMonth(
                    o.PeriodStart,
                    o.Amount,
                    o.Pending,
                    o.Exists && o.Pending <= 0,
                    o.PeriodStart == suggested))
                .ToList();
            return new CashFeeMember(
                member.Id, name, member.Alias, member.MemberNumber, HasMonthlyFee: true, months);
        }
        catch (Exception ex) when (ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return new CashFeeMember(
                member.Id, name, member.Alias, member.MemberNumber, HasMonthlyFee: false, []);
        }
    }
}
