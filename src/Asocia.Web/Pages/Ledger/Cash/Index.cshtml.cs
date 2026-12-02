using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Pages.Fees;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.Cash;

// Caja de efectivo: saldo actual, apunte rapido, cobro de cuota en efectivo
// y listado con filtros, saldo acumulado por fila y totales del filtro.
// La pagina recoge la entrada y pinta; el calculo lo hace el servicio de
// consulta y las escrituras, ICashBookService.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    ICashBookQueryService cashBookQuery,
    ICashBookService cashBook,
    ICurrentMember current,
    TimeProvider timeProvider,
    LocalTime clock,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    [BindProperty]
    public CashEntryInput NewEntry { get; set; } = new();

    public IReadOnlyList<CashAccountOption> Accounts { get; private set; } = [];

    public int? CashAccountId { get; private set; }

    public string? Month { get; private set; }

    public string? From { get; private set; }

    public string? To { get; private set; }

    public int? CategoryId { get; private set; }

    public IReadOnlyList<LedgerCategoryItem> Categories { get; private set; } = [];

    public List<MonthChoice> Months { get; private set; } = [];

    public IReadOnlyList<CashEntryRow> Rows { get; private set; } = [];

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
        var page = await LoadAsync(cashAccountId, month, from, to, filterCategoryId, ct);

        var members = await cashBookQuery.SearchFeeMembersAsync(q, page.Today, ct);
        Picker = new FeeMemberPicker(CashAccountId, members, TodayText);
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
                new CashEntryCreateCommand(
                    cashAccountId,
                    NewEntry.Date.Value,
                    NewEntry.Description,
                    signedAmount,
                    NewEntry.CategoryId,
                    reviewer.Value),
                ct);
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
                new CashFeePaymentCommand(
                    memberId, feeMonth, amount, paidOn, cashAccountId, reviewer.Value),
                ct);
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

    private async Task<CashBookPage> LoadAsync(
        int? cashAccountId, string? month, string? from, string? to, int? filterCategoryId,
        CancellationToken ct)
    {
        var parsedMonth = TryParseMonth(month, out var value) ? value : (DateOnly?)null;
        var fromDate = DateText.TryParse(from, out var parsedFrom) ? parsedFrom : (DateOnly?)null;
        var toDate = DateText.TryParse(to, out var parsedTo) ? parsedTo : (DateOnly?)null;

        From = NormalizeDate(from);
        To = NormalizeDate(to);
        Month = parsedMonth is null ? null : MonthKey(parsedMonth.Value);
        CategoryId = filterCategoryId;

        var page = await cashBookQuery.GetPageAsync(
            new CashBookQuery(cashAccountId, parsedMonth, fromDate, toDate, filterCategoryId), ct);

        Accounts = page.Accounts;
        CashAccountId = page.AccountId;
        Categories = page.Categories;
        Rows = page.Rows;
        CurrentBalance = page.CurrentBalance;
        TotalIncomes = page.TotalIncomes;
        TotalExpenses = page.TotalExpenses;
        TodayText = DateText.Format(page.Today);
        NewEntry.Date ??= page.Today;
        Months = page.Months
            .Select(m => new MonthChoice(
                MonthKey(m), MonthlyFeeLabel.ForMonth(m, CultureInfo.CurrentCulture)))
            .ToList();

        return page;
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

    public sealed record FeeMemberPicker(
        int? CashAccountId, IReadOnlyList<CashFeeMember> Members, string Today);
}
