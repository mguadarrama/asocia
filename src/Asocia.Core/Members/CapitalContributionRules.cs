using Asocia.Core.Fees;

namespace Asocia.Core.Members;

// Reglas puras del capital social (sin base de datos): el saldo y la
// existencia del socio los comprueba el servicio.
public static class CapitalContributionRules
{
    public const int ConceptMaxLength = 500;

    public static decimal ValidateAmount(decimal amount)
    {
        if (amount == 0m)
        {
            throw new CapitalContributionException(CapitalErrorCode.AmountZero);
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new CapitalContributionException(CapitalErrorCode.AmountDecimals);
        }

        return amount;
    }

    public static string? ValidateConcept(string? concept)
    {
        var trimmed = string.IsNullOrWhiteSpace(concept) ? null : concept.Trim();
        if (trimmed is { Length: > ConceptMaxLength })
        {
            throw new CapitalContributionException(CapitalErrorCode.ConceptTooLong);
        }

        return trimmed;
    }
}
