using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Estado de cuentas entre dos fechas. Hace un numero fijo de consultas
// (cuentas, movimientos, categorias, cajas, apuntes y los pagos de cuota que
// necesita el detalle) y todo el calculo se hace en memoria.
//
// El saldo del banco sale del campo Balance de los movimientos importados.
// Dentro de un mismo dia el ultimo movimiento es el que cierra la cadena:
// se reconstruye con la regla «Balance del anterior + Amount = Balance» y,
// si no se puede, se usa el orden por Id y se avisa en el informe.
public sealed class AccountStatementReportService(AsociaDbContext db, ICashBookService cashBook)
    : IAccountStatementReport
{
    public async Task<AccountStatementReport> BuildAsync(
        DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from)
        {
            throw new ArgumentException(
                "La fecha final no puede ser anterior a la inicial.", nameof(to));
        }

        var dayBefore = from.AddDays(-1);

        var bankAccounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .ToListAsync(ct);

        // Todo el historial hasta 'to': hace falta para cerrar la cadena de
        // saldos del dia anterior al periodo.
        var transactions = await db.BankTransactions
            .AsNoTracking()
            .Where(t => t.BookingDate <= to)
            .ToListAsync(ct);

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .ToListAsync(ct);
        var categoryById = categories.ToDictionary(c => c.Id);

        var cashAccounts = await db.CashAccounts
            .AsNoTracking()
            .Where(a => a.IsActive)
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

        var cashEntries = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccount != null && e.CashAccount.IsActive
                && e.Date >= from && e.Date <= to)
            .ToListAsync(ct);

        var months = BuildMonths(from, to);
        var bankMonths = months.ToDictionary(m => m, _ => new MonthBucket());
        var cashMonths = months.ToDictionary(m => m, _ => new MonthBucket());
        var bankClosings = months.ToDictionary(m => m, _ => 0m);
        var cashClosings = months.ToDictionary(m => m, _ => 0m);

        var warnings = new List<AccountStatementWarning>();
        var bankBalances = new List<AccountBalance>();
        var periodTransactions = new List<BankTransaction>();

        foreach (var account in bankAccounts)
        {
            var accountTransactions = transactions
                .Where(t => t.BankAccountId == account.Id)
                .ToList();
            var ordered = OrderByBalanceChain(
                accountTransactions, out var chainBroken, out var balanceMissing);

            if (chainBroken)
            {
                warnings.Add(new AccountStatementWarning(
                    AccountStatementWarningKind.BankChainNotReconstructed, account.DisplayName));
            }

            if (balanceMissing)
            {
                warnings.Add(new AccountStatementWarning(
                    AccountStatementWarningKind.BankBalanceMissing, account.DisplayName));
            }

            var opening = 0m;
            if (!TryBalanceAt(ordered, dayBefore, out opening))
            {
                opening = 0m;
                warnings.Add(new AccountStatementWarning(
                    AccountStatementWarningKind.BankBalanceMissing, account.DisplayName));
            }

            var closing = 0m;
            if (!TryBalanceAt(ordered, to, out closing))
            {
                closing = 0m;
                warnings.Add(new AccountStatementWarning(
                    AccountStatementWarningKind.BankBalanceMissing, account.DisplayName));
            }

            bankBalances.Add(new AccountBalance(account.DisplayName, opening, closing));

            foreach (var transaction in ordered)
            {
                if (transaction.BookingDate < from || transaction.BookingDate > to)
                {
                    continue;
                }

                periodTransactions.Add(transaction);
                var bucket = bankMonths[FirstOfMonth(transaction.BookingDate)];
                var category = CategoryOf(transaction.CategoryId, categoryById);
                if (category?.Kind == LedgerCategoryKind.Transfer)
                {
                    bucket.Transfers += transaction.Amount;
                }
                else if (transaction.Amount > 0)
                {
                    bucket.Incomes += transaction.Amount;
                }
                else
                {
                    bucket.Expenses -= transaction.Amount;
                }
            }

            foreach (var month in months)
            {
                if (TryBalanceAt(ordered, Min(EndOfMonth(month), to), out var monthClosing))
                {
                    bankClosings[month] += monthClosing;
                }
            }
        }

        var cashBalances = new List<AccountBalance>();
        var periodCashEntries = new List<CashEntry>();

        foreach (var account in cashAccounts)
        {
            // El saldo inicial de la caja sale del servicio de caja, que suma
            // el saldo de apertura y todos los apuntes hasta el dia anterior.
            var opening = await cashBook.GetBalanceAsync(account.Id, dayBefore, ct);
            var accountEntries = cashEntries
                .Where(e => e.CashAccountId == account.Id)
                .OrderBy(e => e.Date)
                .ThenBy(e => e.Id)
                .ToList();
            var closing = opening + accountEntries.Sum(e => e.Amount);
            cashBalances.Add(new AccountBalance(account.Name, opening, closing));

            foreach (var entry in accountEntries)
            {
                periodCashEntries.Add(entry);
                var bucket = cashMonths[FirstOfMonth(entry.Date)];
                var category = CategoryOf(entry.CategoryId, categoryById);
                if (category?.Kind == LedgerCategoryKind.Transfer)
                {
                    bucket.Transfers += entry.Amount;
                }
                else if (entry.Amount > 0)
                {
                    bucket.Incomes += entry.Amount;
                }
                else
                {
                    bucket.Expenses -= entry.Amount;
                }
            }

            foreach (var month in months)
            {
                var limit = Min(EndOfMonth(month), to);
                cashClosings[month] += opening
                    + accountEntries.Where(e => e.Date <= limit).Sum(e => e.Amount);
            }
        }

        var monthlyRows = months
            .Select(month => new MonthlyStatement(
                month,
                bankMonths[month].Incomes,
                bankMonths[month].Expenses,
                bankMonths[month].Transfers,
                bankClosings[month],
                cashMonths[month].Incomes,
                cashMonths[month].Expenses,
                cashMonths[month].Transfers,
                cashClosings[month]))
            .ToList();

        var (incomeTotals, expenseTotals, transfers) = BuildCategoryTotals(
            periodTransactions, periodCashEntries, categoryById);

        var details = await BuildDetailsAsync(
            months, periodTransactions, periodCashEntries, categoryById, ct);

        return new AccountStatementReport(
            from,
            to,
            bankBalances,
            cashBalances,
            monthlyRows,
            incomeTotals,
            expenseTotals,
            transfers,
            details,
            warnings
                .Distinct()
                .OrderBy(w => w.AccountName, StringComparer.Ordinal)
                .ThenBy(w => w.Kind)
                .ToList());
    }

    // Totales del periodo: banco y caja juntos. Los traspasos no cuentan
    // como ingreso ni como gasto; las cuotas de socios van en su propio
    // grupo (movimientos Matched del banco y cobros de caja).
    private static (List<CategoryTotal> Incomes, List<CategoryTotal> Expenses, decimal Transfers)
        BuildCategoryTotals(
            IReadOnlyList<BankTransaction> transactions,
            IReadOnlyList<CashEntry> cashEntries,
            IReadOnlyDictionary<int, LedgerCategory> categories)
    {
        var incomes = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var expenses = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var unclassifiedIncomes = 0m;
        var unclassifiedExpenses = 0m;
        var memberFees = 0m;
        var transfers = 0m;

        foreach (var transaction in transactions)
        {
            var category = CategoryOf(transaction.CategoryId, categories);
            if (category?.Kind == LedgerCategoryKind.Transfer)
            {
                transfers += transaction.Amount;
                continue;
            }

            if (transaction.Amount > 0 && transaction.Status == BankTransactionStatus.Matched)
            {
                memberFees += transaction.Amount;
                continue;
            }

            if (transaction.Amount > 0)
            {
                Add(incomes, category, transaction.Amount, ref unclassifiedIncomes);
            }
            else
            {
                Add(expenses, category, -transaction.Amount, ref unclassifiedExpenses);
            }
        }

        foreach (var entry in cashEntries)
        {
            var category = CategoryOf(entry.CategoryId, categories);
            if (category?.Kind == LedgerCategoryKind.Transfer)
            {
                transfers += entry.Amount;
                continue;
            }

            if (entry.Amount > 0 && entry.FeePaymentId.HasValue)
            {
                memberFees += entry.Amount;
                continue;
            }

            if (entry.Amount > 0)
            {
                Add(incomes, category, entry.Amount, ref unclassifiedIncomes);
            }
            else
            {
                Add(expenses, category, -entry.Amount, ref unclassifiedExpenses);
            }
        }

        return (ToTotals(incomes, unclassifiedIncomes, memberFees),
            ToTotals(expenses, unclassifiedExpenses, memberFees: null),
            transfers);
    }

    private static void Add(
        Dictionary<string, decimal> bucket,
        LedgerCategory? category,
        decimal amount,
        ref decimal unclassified)
    {
        if (category is null)
        {
            unclassified += amount;
            return;
        }

        bucket[category.Name] = bucket.GetValueOrDefault(category.Name) + amount;
    }

    private static List<CategoryTotal> ToTotals(
        Dictionary<string, decimal> named,
        decimal unclassified,
        decimal? memberFees)
    {
        var totals = named
            .Where(pair => pair.Value != 0)
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new CategoryTotal(
                CategoryTotalKind.Category, pair.Key, pair.Value))
            .ToList();

        if (memberFees is > 0)
        {
            totals.Insert(0, new CategoryTotal(
                CategoryTotalKind.MemberFees, null, memberFees.Value));
        }

        if (unclassified != 0)
        {
            totals.Add(new CategoryTotal(
                CategoryTotalKind.Unclassified, null, unclassified));
        }

        return totals;
    }

    // Detalle del mes: movimientos del banco y apuntes de caja, con el socio
    // (y los meses que cubre) o la categoria a la que estan asignados.
    private async Task<List<MonthDetail>> BuildDetailsAsync(
        IReadOnlyList<DateOnly> months,
        IReadOnlyList<BankTransaction> transactions,
        IReadOnlyList<CashEntry> cashEntries,
        IReadOnlyDictionary<int, LedgerCategory> categories,
        CancellationToken ct)
    {
        var transactionIds = transactions.Select(t => t.Id).ToList();
        var paymentsByTransaction = new Dictionary<int, List<BankPaymentInfo>>();
        if (transactionIds.Count > 0)
        {
            var payments = await (
                from payment in db.FeePayments.AsNoTracking()
                join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
                join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
                where payment.BankTransactionId != null
                    && transactionIds.Contains(payment.BankTransactionId.Value)
                orderby payment.Id
                select new BankPaymentInfo(
                    payment.BankTransactionId!.Value,
                    member.Alias,
                    member.FirstName,
                    member.LastName,
                    charge.Concept))
                .ToListAsync(ct);

            paymentsByTransaction = payments
                .GroupBy(p => p.TransactionId)
                .ToDictionary(g => g.Key, g => g.ToList());
        }

        var cashPaymentIds = cashEntries
            .Where(e => e.FeePaymentId.HasValue)
            .Select(e => e.FeePaymentId!.Value)
            .Distinct()
            .ToList();
        var cashMemberNames = new Dictionary<int, string>();
        if (cashPaymentIds.Count > 0)
        {
            var rows = await (
                from payment in db.FeePayments.AsNoTracking()
                join charge in db.FeeCharges.AsNoTracking() on payment.FeeChargeId equals charge.Id
                join member in db.Members.AsNoTracking() on charge.MemberId equals member.Id
                where cashPaymentIds.Contains(payment.Id)
                select new { PaymentId = payment.Id, member.Alias, member.FirstName, member.LastName })
                .ToListAsync(ct);

            foreach (var row in rows)
            {
                cashMemberNames[row.PaymentId] = string.IsNullOrWhiteSpace(row.Alias)
                    ? $"{row.FirstName} {row.LastName}".Trim()
                    : row.Alias;
            }
        }

        var details = new List<MonthDetail>(months.Count);
        foreach (var month in months)
        {
            var bankRows = transactions
                .Where(t => FirstOfMonth(t.BookingDate) == month)
                .OrderBy(t => t.BookingDate)
                .ThenBy(t => t.Id)
                .Select(t =>
                {
                    AssignedMember? member = null;
                    IReadOnlyList<string> concepts = [];
                    if (t.Status == BankTransactionStatus.Matched
                        && paymentsByTransaction.TryGetValue(t.Id, out var transactionPayments)
                        && transactionPayments.Count > 0)
                    {
                        var first = transactionPayments[0];
                        member = new AssignedMember(
                            first.Alias,
                            $"{first.FirstName} {first.LastName}".Trim());
                        concepts = transactionPayments.Select(p => p.Concept).ToList();
                    }

                    return new BankMovementRow(
                        t.BookingDate,
                        t.Movement,
                        t.Details,
                        t.Amount,
                        member?.Alias,
                        member?.FullName,
                        concepts,
                        CategoryOf(t.CategoryId, categories)?.Name);
                })
                .ToList();

            var cashRows = cashEntries
                .Where(e => FirstOfMonth(e.Date) == month)
                .OrderBy(e => e.Date)
                .ThenBy(e => e.Id)
                .Select(e =>
                {
                    string? memberName = null;
                    if (e.FeePaymentId is { } paymentId)
                    {
                        cashMemberNames.TryGetValue(paymentId, out memberName);
                    }

                    return new CashMovementRow(
                        e.Date,
                        e.Description,
                        e.Amount,
                        CategoryOf(e.CategoryId, categories)?.Name,
                        memberName);
                })
                .ToList();

            details.Add(new MonthDetail(month, bankRows, cashRows));
        }

        return details;
    }

    private static List<DateOnly> BuildMonths(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var month = FirstOfMonth(from); month <= to; month = month.AddMonths(1))
        {
            months.Add(month);
        }

        return months;
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static DateOnly EndOfMonth(DateOnly month) => month.AddMonths(1).AddDays(-1);

    private static DateOnly Min(DateOnly first, DateOnly second) => first < second ? first : second;

    private static LedgerCategory? CategoryOf(
        int? categoryId, IReadOnlyDictionary<int, LedgerCategory> categories) =>
        categoryId is { } id && categories.TryGetValue(id, out var category)
            ? category
            : null;

    // Ordena los movimientos por fecha y, dentro de cada dia, por la cadena
    // que forman sus saldos. Si un dia no se puede reconstruir, se ordena por
    // Id (orden de importacion) y se avisa.
    private static List<BankTransaction> OrderByBalanceChain(
        List<BankTransaction> transactions,
        out bool chainBroken,
        out bool balanceMissing)
    {
        chainBroken = false;
        balanceMissing = transactions.Any(t => t.Balance is null);

        var ordered = new List<BankTransaction>(transactions.Count);
        foreach (var day in transactions
            .GroupBy(t => t.BookingDate)
            .OrderBy(group => group.Key))
        {
            var dayTransactions = day.ToList();
            if (dayTransactions.Count == 1)
            {
                ordered.Add(dayTransactions[0]);
                continue;
            }

            if (TryOrderDay(dayTransactions, out var dayOrder))
            {
                ordered.AddRange(dayOrder);
            }
            else
            {
                chainBroken = true;
                ordered.AddRange(dayTransactions.OrderBy(t => t.Id));
            }
        }

        return ordered;
    }

    // Reconstruye el orden de un dia: 'next' va despues de 'prev' cuando su
    // Balance es el de 'prev' mas su propio Amount. Tiene que quedar una
    // cadena unica que pase por todos los movimientos del dia.
    private static bool TryOrderDay(
        List<BankTransaction> transactions, out List<BankTransaction> ordered)
    {
        ordered = [];
        if (transactions.Any(t => t.Balance is null))
        {
            return false;
        }

        var successors = new Dictionary<int, int>();
        var predecessors = new Dictionary<int, int>();
        foreach (var next in transactions)
        {
            var previous = transactions
                .Where(candidate => candidate.Id != next.Id
                    && candidate.Balance!.Value + next.Amount == next.Balance!.Value)
                .ToList();
            if (previous.Count > 1)
            {
                return false;
            }

            if (previous.Count == 1)
            {
                var predecessor = previous[0];
                if (successors.ContainsKey(predecessor.Id)
                    || predecessors.ContainsKey(next.Id))
                {
                    return false;
                }

                successors[predecessor.Id] = next.Id;
                predecessors[next.Id] = predecessor.Id;
            }
        }

        var starts = transactions
            .Where(t => !predecessors.ContainsKey(t.Id))
            .ToList();
        if (starts.Count != 1)
        {
            return false;
        }

        var byId = transactions.ToDictionary(t => t.Id);
        var current = starts[0];
        var seen = new HashSet<int>();
        while (true)
        {
            if (!seen.Add(current.Id))
            {
                return false;
            }

            ordered.Add(current);
            if (!successors.TryGetValue(current.Id, out var nextId))
            {
                break;
            }

            current = byId[nextId];
        }

        return ordered.Count == transactions.Count;
    }

    // Saldo al cierre de 'date'. Si no hay ningun movimiento anterior, se
    // despeja del primero posterior (su Balance menos su Amount), que es el
    // mismo calculo que pide el informe para el primer movimiento del
    // periodo. Devuelve false si no hay ningun saldo del que partir.
    private static bool TryBalanceAt(
        IReadOnlyList<BankTransaction> ordered, DateOnly date, out decimal value)
    {
        value = 0m;
        var lastIndex = -1;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].BookingDate > date)
            {
                break;
            }

            lastIndex = i;
        }

        if (lastIndex >= 0)
        {
            for (var anchor = lastIndex; anchor >= 0; anchor--)
            {
                if (ordered[anchor].Balance is not { } balance)
                {
                    continue;
                }

                var result = balance;
                for (var i = anchor + 1; i <= lastIndex; i++)
                {
                    result += ordered[i].Amount;
                }

                value = result;
                return true;
            }

            return false;
        }

        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Balance is not { } balance)
            {
                continue;
            }

            var result = balance;
            for (var k = 0; k <= i; k++)
            {
                result -= ordered[k].Amount;
            }

            value = result;
            return true;
        }

        return ordered.Count == 0;
    }

    private sealed class MonthBucket
    {
        public decimal Incomes { get; set; }

        public decimal Expenses { get; set; }

        public decimal Transfers { get; set; }
    }

    private sealed record AssignedMember(string? Alias, string FullName);

    private sealed record BankPaymentInfo(
        int TransactionId,
        string? Alias,
        string FirstName,
        string LastName,
        string Concept);
}
