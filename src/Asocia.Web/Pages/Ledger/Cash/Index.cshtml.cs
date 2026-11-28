using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Cash;

// Caja de efectivo: saldo actual, apunte rapido, cobro de cuota en efectivo
// y listado con filtros, saldo acumulado por fila y totales del filtro.
// Los formularios funcionan sin JavaScript (POST + redireccion); el buscador
// de socios usa htmx y tiene su alternativa GET sin JavaScript.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    AsociaDbContext db,
    ICashBookService cashBook,
    IRecurringFeeService recurring,
    ICurrentMember current,
    TimeProvider timeProvider,
    LocalTime clock,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashEntryInput NewEntry { get; set; } = new();

    public List<CashAccount> Accounts { get; private set; } = [];

    public int? CashAccountId { get; private set; }

    public string? Month { get; private set; }

    public string? From { get; private set; }

    public string? To { get; private set; }

    public int? CategoryId { get; private set; }

    public List<LedgerCategory> Categories { get; private set; } = [];

    public List<LedgerCategory> IncomeCategories => Categories
        .Where(c => c.IsActive && (c.Kind == LedgerCategoryKind.Income || c.Kind == LedgerCategoryKind.Transfer))
        .ToList();

    public List<LedgerCategory> ExpenseCategories => Categories
        .Where(c => c.IsActive && (c.Kind == LedgerCategoryKind.Expense || c.Kind == LedgerCategoryKind.Transfer))
        .ToList();

    public List<MonthChoice> Months { get; private set; } = [];

    public List<Row> Rows { get; private set; } = [];

    public decimal CurrentBalance { get; private set; }

    public decimal TotalIncomes { get; private set; }

    public decimal TotalExpenses { get; private set; }

    public decimal TotalNet => TotalIncomes - TotalExpenses;

    // Resultado del buscador de socios cuando no hay htmx.
    public FeeMemberPicker? Picker { get; private set; }

    public string TodayText { get; private set; } = "";

    public bool DatesFiltered =>
        Month is not null
        || DateText.TryParse(From, out _)
        || DateText.TryParse(To, out _);

    public bool HasFilters => DatesFiltered || CategoryId is not null;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(
        int? cashAccountId, string? month, string? from, string? to, int? filterCategoryId, CancellationToken ct)
    {
        await LoadAsync(cashAccountId, month, from, to, filterCategoryId, ct);
    }

    public async Task<IActionResult> OnGetSearchMembersAsync(
        int? cashAccountId, string? q, string? month, string? from, string? to, int? filterCategoryId,
        CancellationToken ct)
    {
        await LoadAsync(cashAccountId, month, from, to, filterCategoryId, ct);

        var today = LocalToday();
        var members = await SearchMembersAsync(q, ct);
        var choices = new List<FeeMember>();
        foreach (var member in members)
        {
            choices.Add(await BuildFeeMemberAsync(member.Id, member.FirstName, member.LastName,
                member.Alias, member.MemberNumber, today, ct));
        }

        Picker = new FeeMemberPicker(CashAccountId, choices, TodayText);
        if (IsHtmx())
        {
            return Partial("_FeeMemberPicker", Picker);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync(
        int cashAccountId,
        string? month,
        string? from,
        string? to,
        int? filterCategoryId,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        if (!MoneyText.TryParse(NewEntry.AmountText, out var amount) || amount <= 0)
        {
            ErrorMessage = L["Cash_Error_AmountInvalid"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        if (MoneyText.DecimalPlaces(amount) > 2)
        {
            ErrorMessage = L["Cash_Error_AmountDecimals"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        if (NewEntry.Date is null)
        {
            ErrorMessage = L["Cash_Error_DateRequired"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        var signedAmount = NewEntry.IsOut ? -amount : amount;

        try
        {
            await cashBook.AddEntryAsync(
                cashAccountId, NewEntry.Date.Value, NewEntry.Description, signedAmount,
                NewEntry.CategoryId, reviewer.Value, ct);
            StatusMessage = L["Cash_EntryCreated"];
        }
        catch (Exception ex) when (ex is ArgumentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException)
        {
            ErrorMessage = FriendlyError(ex);
        }

        return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
    }

    public async Task<IActionResult> OnPostDeleteAsync(
        int entryId,
        int cashAccountId,
        string? month,
        string? from,
        string? to,
        int? filterCategoryId,
        CancellationToken ct)
    {
        try
        {
            await cashBook.DeleteEntryAsync(entryId, ct);
            StatusMessage = L["Cash_EntryDeleted"];
        }
        catch (KeyNotFoundException)
        {
            ErrorMessage = L["Cash_Error_NotFound"];
        }

        return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
    }

    public async Task<IActionResult> OnPostRecordFeePaymentAsync(
        int cashAccountId,
        int memberId,
        string? chosenMonth,
        string? amountText,
        string? date,
        string? month,
        string? from,
        string? to,
        int? filterCategoryId,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        if (!TryParseMonth(chosenMonth, out var feeMonth))
        {
            ErrorMessage = L["Cash_Fee_Error_MonthRequired"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        if (!MoneyText.TryParse(amountText, out var amount) || amount <= 0)
        {
            ErrorMessage = L["Cash_Error_AmountInvalid"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        if (MoneyText.DecimalPlaces(amount) > 2)
        {
            ErrorMessage = L["Cash_Error_AmountDecimals"];
            return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
        }

        if (!DateText.TryParse(date, out var paidOn))
        {
            paidOn = LocalToday();
        }

        try
        {
            await cashBook.RecordFeeCashPaymentAsync(
                memberId, feeMonth, amount, paidOn, cashAccountId, reviewer.Value, ct);
            StatusMessage = L["Cash_Fee_Recorded"];
        }
        catch (Exception ex) when (ex is ArgumentException
            || ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is FeeOverpaymentException)
        {
            ErrorMessage = FriendlyError(ex);
        }

        return RedirectToFilters(cashAccountId, month, from, to, filterCategoryId);
    }

    private async Task LoadAsync(
        int? cashAccountId, string? month, string? from, string? to, int? filterCategoryId,
        CancellationToken ct)
    {
        var today = LocalToday();
        TodayText = DateText.Format(today);
        NewEntry.Date ??= today;

        Accounts = await db.CashAccounts
            .AsNoTracking()
            .OrderByDescending(a => a.IsActive)
            .ThenBy(a => a.Name)
            .ToListAsync(ct);
        CashAccountId = cashAccountId ?? Accounts.FirstOrDefault(a => a.IsActive)?.Id ?? Accounts.FirstOrDefault()?.Id;
        From = NormalizeDate(from);
        To = NormalizeDate(to);
        Month = TryParseMonth(month, out var parsedMonth) ? MonthKey(parsedMonth) : null;
        CategoryId = filterCategoryId;

        Categories = await db.LedgerCategories
            .AsNoTracking()
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        if (CashAccountId is null)
        {
            return;
        }

        var account = Accounts.First(a => a.Id == CashAccountId);
        var entries = await cashBook.GetEntriesAsync(CashAccountId.Value, ct);

        // Nombres de los socios de los cobros de cuota: una sola consulta.
        var paymentIds = entries
            .Where(e => e.FeePaymentId.HasValue)
            .Select(e => e.FeePaymentId!.Value)
            .ToList();
        var memberNames = new Dictionary<int, string?>();
        if (paymentIds.Count > 0)
        {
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
        }

        var byId = Categories.ToDictionary(c => c.Id);
        var running = account.OpeningBalance;
        var all = new List<Row>(entries.Count);
        foreach (var entry in entries)
        {
            running += entry.Amount;
            LedgerCategory? category = null;
            if (entry.CategoryId is { } id)
            {
                byId.TryGetValue(id, out category);
            }

            string? memberName = null;
            if (entry.FeePaymentId is { } paymentId)
            {
                memberNames.TryGetValue(paymentId, out memberName);
            }

            all.Add(new Row(entry, running, category, memberName));
        }

        CurrentBalance = running;

        Months = entries
            .Select(e => new DateOnly(e.Date.Year, e.Date.Month, 1))
            .Append(new DateOnly(today.Year, today.Month, 1))
            .Distinct()
            .OrderByDescending(m => m)
            .Select(m => new MonthChoice(MonthKey(m), MonthlyFeeLabel.ForMonth(m, CultureInfo.CurrentCulture)))
            .ToList();

        var (fromDate, toDate) = ResolveDates();
        var filtered = all
            .Where(r => fromDate is null || r.Entry.Date >= fromDate)
            .Where(r => toDate is null || r.Entry.Date <= toDate)
            .Where(r => CategoryId is null || r.Entry.CategoryId == CategoryId)
            .ToList();

        TotalIncomes = filtered.Where(r => r.Entry.Amount > 0).Sum(r => r.Entry.Amount);
        TotalExpenses = -filtered.Where(r => r.Entry.Amount < 0).Sum(r => r.Entry.Amount);

        // Mas reciente arriba, como el resto de listados; el saldo de cada
        // fila se calculo de mas antiguo a mas nuevo.
        filtered.Reverse();
        Rows = filtered;
    }

    private (DateOnly? From, DateOnly? To) ResolveDates()
    {
        if (TryParseMonth(Month, out var month))
        {
            return (
                RecurringFeeCalendar.FirstOfMonth(month),
                RecurringFeeCalendar.FirstOfMonth(month).AddMonths(1).AddDays(-1));
        }

        DateOnly? fromDate = DateText.TryParse(From, out var parsedFrom) ? parsedFrom : null;
        DateOnly? toDate = DateText.TryParse(To, out var parsedTo) ? parsedTo : null;
        return (fromDate, toDate);
    }

    private async Task<List<MemberSearchRow>> SearchMembersAsync(string? query, CancellationToken ct)
    {
        var clean = (query ?? "").Trim();
        if (clean.Length == 0)
        {
            return [];
        }

        // El cobro en efectivo es de socios: las cuentas técnicas no salen.
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .OrderBy(m => m.MemberNumber)
            .ToListAsync(ct);

        var numeric = int.TryParse(clean, out var number);
        return members
            .Where(m =>
                (numeric && m.MemberNumber == number)
                || m.FirstName.Contains(clean, StringComparison.OrdinalIgnoreCase)
                || m.LastName.Contains(clean, StringComparison.OrdinalIgnoreCase)
                || (m.Alias is not null && m.Alias.Contains(clean, StringComparison.OrdinalIgnoreCase)))
            .Take(8)
            .Select(m => new MemberSearchRow(
                m.Id, m.FirstName, m.LastName, m.Alias, m.MemberNumber))
            .ToList();
    }

    private async Task<FeeMember> BuildFeeMemberAsync(
        int memberId,
        string firstName,
        string lastName,
        string? alias,
        int? number,
        DateOnly today,
        CancellationToken ct)
    {
        var name = $"{firstName} {lastName}".Trim();
        try
        {
            var options = await recurring.GetMonthOptionsAsync(memberId, today, ct: ct);
            var suggested = options.FirstOrDefault(o => o.Pending > 0)?.PeriodStart;
            var months = options
                .Select(o => new FeeMonth(
                    o.PeriodStart,
                    o.Amount,
                    o.Pending,
                    o.Exists && o.Pending <= 0,
                    o.PeriodStart == suggested))
                .ToList();
            return new FeeMember(memberId, name, alias, number, HasMonthlyFee: true, months);
        }
        catch (Exception ex) when (ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return new FeeMember(memberId, name, alias, number, HasMonthlyFee: false, []);
        }
    }

    private IActionResult RedirectToFilters(
        int cashAccountId, string? month, string? from, string? to, int? filterCategoryId) =>
        RedirectToPage("/Ledger/Cash/Index", new
        {
            cashAccountId,
            month,
            from,
            to,
            filterCategoryId,
        });

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

    private string FriendlyError(Exception ex) => ex switch
    {
        FeeOverpaymentException => L["Cash_Fee_Error_Overpayment"],
        FeeChargeOutsideMembershipException => L["Cash_Fee_Error_OutsideMembership"],
        ArgumentException => L["Cash_Error_InvalidData"],
        KeyNotFoundException => L["Cash_Error_NotFound"],
        InvalidOperationException => L["Cash_Error_InvalidData"],
        _ => L["Cash_Error_Unexpected"],
    };

    // «Hoy» es la fecha de la asociación (zona horaria configurada), no la
    // UTC: a las 22:30 UTC del 30 de junio en Madrid ya es 1 de julio.
    private DateOnly LocalToday() =>
        DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));

    private static string? NormalizeDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateText.TryParse(value, out var date)
                ? DateText.Format(date)
                : value.Trim();

    private static bool TryParseMonth(string? text, out DateOnly month)
    {
        month = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (text.Length == 7 && RecurringFeeCalendar.TryParseConcept(text, out month))
        {
            return true;
        }

        if (DateOnly.TryParse(text, out var date))
        {
            month = new DateOnly(date.Year, date.Month, 1);
            return true;
        }

        return false;
    }

    private static string MonthKey(DateOnly month) =>
        month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public sealed record MonthChoice(string Value, string Label);

    public sealed record Row(
        CashEntry Entry,
        decimal BalanceAfter,
        LedgerCategory? Category,
        string? MemberName);

    public sealed record FeeMember(
        int MemberId,
        string Name,
        string? Alias,
        int? Number,
        bool HasMonthlyFee,
        List<FeeMonth> Months);

    public sealed record FeeMonth(
        DateOnly PeriodStart,
        decimal Amount,
        decimal Pending,
        bool Paid,
        bool Suggested);

    public sealed record FeeMemberPicker(int? CashAccountId, List<FeeMember> Members, string Today);

    private sealed record MemberSearchRow(
        int Id, string FirstName, string LastName, string? Alias, int? MemberNumber);
}
