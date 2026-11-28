using Asocia.Core.Fees;
using Asocia.Web.Resources.Fees;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Una cuota con sus importes ya calculados para mostrar en las listas.
public sealed record ChargeRow(
    FeeCharge Charge,
    decimal Paid,
    decimal Pending,
    FeeChargeStatus Status,
    bool Overdue);

public static class ChargePresentation
{
    public static ChargeRow ToRow(FeeCharge charge, DateOnly today)
    {
        var paid = charge.Payments.Sum(p => p.Amount);
        var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);
        return new ChargeRow(charge, paid, state.PendingAmount, state.Status, state.IsOverdue);
    }

    public static string StatusLabel(IStringLocalizer<FeesText> l, ChargeRow row)
    {
        var label = l[$"Status_{row.Status}"].Value;
        return row.Overdue ? $"{label} ({l["Charges_Overdue"].Value})" : label;
    }

    public static string Money(decimal amount) => amount.ToString("N2") + " €";
}
