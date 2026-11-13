using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

// Datos del formulario de crear y editar tipos de cuota. El importe viaja
// como texto para aceptar tanto la coma como el punto como separador
// decimal (12,50 y 12.50) y se valida a mano con TryValidate, que deja los
// errores en el ModelState con el prefijo "Input".
public sealed class FeeTypeInput
{
    public string Name { get; set; } = "";

    public FeeKind Kind { get; set; } = FeeKind.Periodic;

    public FeePeriod Period { get; set; } = FeePeriod.Annual;

    public string AmountText { get; set; } = "";

    public string? Description { get; set; }

    public static FeeTypeInput FromEntity(FeeType feeType) =>
        new()
        {
            Name = feeType.Name,
            Kind = feeType.Kind,
            Period = feeType.Period,
            AmountText = feeType.DefaultAmount.ToString("N2", CultureInfo.CurrentCulture),
            Description = feeType.Description,
        };

    public bool TryValidate(ModelStateDictionary modelState, IStringLocalizer<FeesText> l, out decimal amount)
    {
        amount = 0;

        var name = Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            modelState.AddModelError("Input.Name", l["Validation_NameRequired"]);
        }
        else if (name.Length > 200)
        {
            modelState.AddModelError("Input.Name", l["Validation_NameTooLong"]);
        }

        if (Kind == FeeKind.Periodic && Period == FeePeriod.None)
        {
            modelState.AddModelError("Input.Period", l["Validation_PeriodRequired"]);
        }
        else if (Kind != FeeKind.Periodic && Period != FeePeriod.None)
        {
            modelState.AddModelError("Input.Period", l["Validation_PeriodMustBeNone"]);
        }

        if (!TryParseAmount(AmountText, out amount))
        {
            modelState.AddModelError(
                "Input.AmountText",
                string.IsNullOrWhiteSpace(AmountText) ? l["Validation_AmountRequired"] : l["Validation_AmountInvalid"]);
        }
        else if (amount <= 0)
        {
            modelState.AddModelError("Input.AmountText", l["Validation_AmountPositive"]);
        }
        else if (DecimalPlaces(amount) > 2)
        {
            modelState.AddModelError("Input.AmountText", l["Validation_AmountDecimals"]);
        }

        if ((Description?.Trim().Length ?? 0) > 1000)
        {
            modelState.AddModelError("Input.Description", l["Validation_DescriptionTooLong"]);
        }

        return modelState.IsValid;
    }

    public void ApplyTo(FeeType feeType, decimal amount)
    {
        feeType.Name = Name.Trim();
        feeType.Kind = Kind;
        feeType.Period = Period;
        feeType.DefaultAmount = amount;
        feeType.Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
    }

    // Acepta "12,50" y "12.50". Si el texto trae coma, los puntos se leen
    // como separadores de miles ("1.234,56").
    internal static bool TryParseAmount(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = text.Trim().Replace("€", "", StringComparison.Ordinal).Replace('\u00a0', ' ').Replace(" ", "", StringComparison.Ordinal);
        if (normalized.Length == 0)
        {
            return false;
        }

        if (normalized.Contains(',', StringComparison.Ordinal))
        {
            normalized = normalized.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
        }

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private static int DecimalPlaces(decimal amount)
    {
        var bits = decimal.GetBits(amount);
        return (bits[3] >> 16) & 0x7f;
    }
}
