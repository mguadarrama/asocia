using Asocia.Core.Fees;
using Asocia.Web.Resources.Fees;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees;

// Traduce los codigos de FeeRuleCode a las claves que ya existen en
// FeesText. Los .resx no cambian: cada codigo nuevo reutiliza el texto que
// la pagina mostraba antes.
internal static class FeeValidationMessages
{
    public static string For(IStringLocalizer<FeesText> l, FeeRuleCode code) => code switch
    {
        FeeRuleCode.MemberNotFound or FeeRuleCode.MemberSystemAccount => l["Val_SelectMember"],

        FeeRuleCode.FeeTypeNotFound
            or FeeRuleCode.FeeTypeMustBePeriodic
            or FeeRuleCode.FeeTypeMustNotBePeriodic
            or FeeRuleCode.TypeNotFound
            or FeeRuleCode.TypeNotMonthly => l["Val_SelectType"],

        FeeRuleCode.ConceptTooLong => l["Validation_ConceptTooLong"],
        FeeRuleCode.ReasonTooLong => l["Validation_ReasonTooLong"],
        FeeRuleCode.NotesTooLong => l["Validation_NotesTooLong"],
        FeeRuleCode.PeriodEndBeforeStart => l["Val_SelectPeriod"],
        FeeRuleCode.TypeHasCharges => l["Error_DeleteWithCharges"],

        FeeRuleCode.TypeNameRequired => l["Validation_NameRequired"],
        FeeRuleCode.TypeNameTooLong => l["Validation_NameTooLong"],
        FeeRuleCode.TypePeriodRequired => l["Validation_PeriodRequired"],
        FeeRuleCode.TypePeriodMustBeNone => l["Validation_PeriodMustBeNone"],
        FeeRuleCode.TypeAmountPositive => l["Validation_AmountPositive"],
        FeeRuleCode.TypeAmountTooManyDecimals => l["Validation_AmountDecimals"],
        FeeRuleCode.TypeDescriptionTooLong => l["Validation_DescriptionTooLong"],
        FeeRuleCode.TypeDueDayRange => l["Validation_DueDayRange"],
        FeeRuleCode.TypeEarlyPaymentDaysRange => l["Validation_EarlyPaymentDaysRange"],

        _ => l["Val_Required"],
    };
}
