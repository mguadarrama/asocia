using Asocia.Core.Fees;
using Asocia.Web.Resources.Fees;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

public static class ChargePresentation
{
    public static string StatusLabel(IStringLocalizer<FeesText> l, FeeChargeItem row)
    {
        var label = l[$"Status_{row.Status}"].Value;
        return row.Overdue ? $"{label} ({l["Charges_Overdue"].Value})" : label;
    }

    public static string Money(decimal amount) => amount.ToString("N2") + " €";
}
