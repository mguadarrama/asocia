using System.Globalization;
using Asocia.Core.Ledger;
using Asocia.Core.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger;

// Estado de cuentas entre dos fechas: banco y caja juntos, con los saldos
// iniciales y finales, el resumen mensual, los totales por categoria y el
// detalle de cada mes. Lo ven la Junta y el tesorero; la pagina solo pinta
// el modelo que calcula IAccountStatementReport.
[Authorize(Policy = Policies.Board)]
public sealed class StatementModel(
    IAccountStatementReport report,
    IAssociationSettingsProvider settings,
    TimeProvider timeProvider,
    LocalTime clock,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public AccountStatementReport Report { get; private set; } = null!;

    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    public string FromText => DateText.Format(From);

    public string ToText => DateText.Format(To);

    public string AssociationName { get; private set; } = "";

    public string GeneratedAtText { get; private set; } = "";

    public decimal TotalIncomeTotals => Report.IncomeTotals.Sum(t => t.Amount);

    public decimal TotalExpenseTotals => Report.ExpenseTotals.Sum(t => t.Amount);

    public decimal TotalBankIncomes => Report.Months.Sum(m => m.BankIncomes);

    public decimal TotalBankExpenses => Report.Months.Sum(m => m.BankExpenses);

    public decimal TotalBankTransfers => Report.Months.Sum(m => m.BankTransfers);

    public decimal TotalCashIncomes => Report.Months.Sum(m => m.CashIncomes);

    public decimal TotalCashExpenses => Report.Months.Sum(m => m.CashExpenses);

    public decimal TotalCashTransfers => Report.Months.Sum(m => m.CashTransfers);

    public decimal TotalIncomes => Report.Months.Sum(m => m.Incomes);

    public decimal TotalExpenses => Report.Months.Sum(m => m.Expenses);

    public decimal TotalTransfers => Report.Months.Sum(m => m.Transfers);

    public async Task OnGetAsync(
        string? from, string? to, string? range, CancellationToken ct)
    {
        var today = LocalToday();
        var (start, end) = ResolveRange(from, to, range, today);
        if (end < start)
        {
            (start, end) = (end, start);
        }

        From = start;
        To = end;
        Report = await report.BuildAsync(start, end, ct);

        var association = await settings.GetAsync(ct);
        AssociationName = string.IsNullOrWhiteSpace(association.Name)
            ? association.ShortName ?? ""
            : association.Name;
        GeneratedAtText = DateText.Format(
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
    }

    // «Este año», «Año anterior» y «Últimos 12 meses» se resuelven en el
    // servidor: los botones rapidos solo mandan su clave.
    private (DateOnly From, DateOnly To) ResolveRange(
        string? from, string? to, string? range, DateOnly today) =>
        range switch
        {
            "year" => (new DateOnly(today.Year, 1, 1), today),
            "previous" => (
                new DateOnly(today.Year - 1, 1, 1),
                new DateOnly(today.Year - 1, 12, 31)),
            "last12" => (new DateOnly(today.Year, today.Month, 1).AddMonths(-11), today),
            _ => (
                DateText.TryParse(from, out var parsedFrom)
                    ? parsedFrom
                    : new DateOnly(today.Year, 1, 1),
                DateText.TryParse(to, out var parsedTo) ? parsedTo : today),
        };

    private DateOnly LocalToday() =>
        DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));

    public string MonthLabel(DateOnly month) =>
        Fees.MonthlyFeeLabel.ForMonth(month, CultureInfo.CurrentCulture);

    // Importes: en rojo los negativos y en verde los positivos. El cero no
    // se colorea.
    public static string? AmountClass(decimal amount) =>
        amount < 0 ? "amount-negative" : amount > 0 ? "amount-positive" : null;

    public string WarningText(AccountStatementWarning warning) =>
        warning.Kind switch
        {
            AccountStatementWarningKind.BankChainNotReconstructed =>
                string.Format(
                    CultureInfo.CurrentCulture,
                    L["Statement_Warning_BankChain"],
                    warning.AccountName),
            _ => string.Format(
                CultureInfo.CurrentCulture,
                L["Statement_Warning_BankBalance"],
                warning.AccountName),
        };

    public string CategoryLabel(CategoryTotal total) =>
        total.Kind switch
        {
            CategoryTotalKind.MemberFees => L["Statement_Categories_MemberFees"],
            CategoryTotalKind.Unclassified => L["Statement_Categories_Unclassified"],
            _ => total.Name ?? "",
        };

    public string? CoverageLabel(IReadOnlyList<string> concepts) =>
        MovementAssignment.CoverageLabel(concepts, CultureInfo.CurrentCulture);
}
