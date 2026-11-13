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

    // Día de vencimiento dentro del mes (1-28). Solo vale con Period Monthly.
    public int DueDay { get; set; } = 10;

    // Días antes de fin de mes desde los que un pago cuenta para el mes
    // siguiente (0-15). Solo vale con Period Monthly.
    public int EarlyPaymentDays { get; set; } = 5;

    public static FeeTypeInput FromEntity(FeeType feeType) =>
        new()
        {
            Name = feeType.Name,
            Kind = feeType.Kind,
            Period = feeType.Period,
            AmountText = MoneyText.Format(feeType.DefaultAmount),
            Description = feeType.Description,
            DueDay = feeType.DueDay,
            EarlyPaymentDays = feeType.EarlyPaymentDays,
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

        if (!MoneyText.TryParse(AmountText, out amount))
        {
            modelState.AddModelError(
                "Input.AmountText",
                string.IsNullOrWhiteSpace(AmountText) ? l["Validation_AmountRequired"] : l["Validation_AmountInvalid"]);
        }
        else if (amount <= 0)
        {
            modelState.AddModelError("Input.AmountText", l["Validation_AmountPositive"]);
        }
        else if (MoneyText.DecimalPlaces(amount) > 2)
        {
            modelState.AddModelError("Input.AmountText", l["Validation_AmountDecimals"]);
        }

        if ((Description?.Trim().Length ?? 0) > 1000)
        {
            modelState.AddModelError("Input.Description", l["Validation_DescriptionTooLong"]);
        }

        // DueDay y EarlyPaymentDays solo valen con periodo mensual.
        if (Kind == FeeKind.Periodic && Period == FeePeriod.Monthly)
        {
            if (DueDay is < 1 or > 28)
            {
                modelState.AddModelError("Input.DueDay", l["Validation_DueDayRange"]);
            }

            if (EarlyPaymentDays is < 0 or > 15)
            {
                modelState.AddModelError("Input.EarlyPaymentDays", l["Validation_EarlyPaymentDaysRange"]);
            }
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
        if (Kind == FeeKind.Periodic && Period == FeePeriod.Monthly)
        {
            feeType.DueDay = DueDay;
            feeType.EarlyPaymentDays = EarlyPaymentDays;
        }
        else
        {
            feeType.DueDay = 10;
            feeType.EarlyPaymentDays = 5;
        }
    }
}
