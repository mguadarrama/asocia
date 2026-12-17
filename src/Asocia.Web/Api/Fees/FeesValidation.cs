using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Validacion de la forma de la entrada, antes de llamar al servicio. Devuelve
// codigos por campo en camelCase (required, max_length, positive...), nunca
// frases. Las reglas de negocio (socio que no existe, tipo que no toca,
// cuota ya anulada...) las sigue lanzando el servicio.
internal static class FeesValidation
{
    private const int FeeTypeNameMaxLength = 200;
    private const int FeeTypeDescriptionMaxLength = 1000;
    private const int ConceptMaxLength = 200;
    private const int NotesMaxLength = 500;
    private const int ReasonMaxLength = 500;

    public static Dictionary<string, string[]> Validate(FeeTypeRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            Add(errors, "name", "required");
        }
        else if (request.Name.Trim().Length > FeeTypeNameMaxLength)
        {
            Add(errors, "name", "max_length");
        }

        if (request.Kind is null)
        {
            Add(errors, "kind", "required");
        }

        if (request.Period is null)
        {
            Add(errors, "period", "required");
        }
        else if (request.Kind == FeeKind.Periodic && request.Period == FeePeriod.None)
        {
            Add(errors, "period", "period_required");
        }
        else if (request.Kind is not null
            && request.Kind != FeeKind.Periodic
            && request.Period != FeePeriod.None)
        {
            Add(errors, "period", "period_must_be_none");
        }

        ValidateAmount(errors, "defaultAmount", request.DefaultAmount);

        if ((request.Description?.Trim().Length ?? 0) > FeeTypeDescriptionMaxLength)
        {
            Add(errors, "description", "max_length");
        }

        if (request.Kind == FeeKind.Periodic && request.Period == FeePeriod.Monthly)
        {
            if (request.DueDay is null)
            {
                Add(errors, "dueDay", "required");
            }
            else if (request.DueDay is < 1 or > 28)
            {
                Add(errors, "dueDay", "due_day_range");
            }

            if (request.EarlyPaymentDays is null)
            {
                Add(errors, "earlyPaymentDays", "required");
            }
            else if (request.EarlyPaymentDays is < 0 or > 15)
            {
                Add(errors, "earlyPaymentDays", "early_payment_days_range");
            }
        }

        return errors;
    }

    public static Dictionary<string, string[]> Validate(FeeChargeCreateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.MemberId is null)
        {
            Add(errors, "memberId", "required");
        }

        if (request.FeeTypeId is null)
        {
            Add(errors, "feeTypeId", "required");
        }

        ValidateAmount(errors, "amount", request.Amount);

        if (request.DueDate is null)
        {
            Add(errors, "dueDate", "required");
        }

        ValidateConcept(errors, request.Concept);

        return errors;
    }

    public static Dictionary<string, string[]> Validate(FeeChargeGenerateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.FeeTypeId is null)
        {
            Add(errors, "feeTypeId", "required");
        }

        if (request.PeriodStart is null)
        {
            Add(errors, "periodStart", "required");
        }

        ValidateAmount(errors, "amount", request.Amount);

        if (request.DueDate is null)
        {
            Add(errors, "dueDate", "required");
        }

        ValidateConcept(errors, request.Concept);

        return errors;
    }

    public static Dictionary<string, string[]> Validate(FeePaymentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        ValidateAmount(errors, "amount", request.Amount);

        if (request.PaidOn is null)
        {
            Add(errors, "paidOn", "required");
        }

        if (request.Method is null)
        {
            Add(errors, "method", "required");
        }

        if ((request.Notes?.Trim().Length ?? 0) > NotesMaxLength)
        {
            Add(errors, "notes", "max_length");
        }

        return errors;
    }

    public static Dictionary<string, string[]> Validate(FeeChargeCancelRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            Add(errors, "reason", "required");
        }
        else if (request.Reason.Trim().Length > ReasonMaxLength)
        {
            Add(errors, "reason", "max_length");
        }

        return errors;
    }

    public static Dictionary<string, string[]> Validate(ReceiptCancelRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            Add(errors, "reason", "required");
        }
        else if (request.Reason.Trim().Length > ReasonMaxLength)
        {
            Add(errors, "reason", "max_length");
        }

        return errors;
    }

    private static void ValidateAmount(
        Dictionary<string, string[]> errors, string field, decimal? amount)
    {
        if (amount is null)
        {
            Add(errors, field, "required");
        }
        else if (amount <= 0)
        {
            Add(errors, field, "positive");
        }
        else if (MoneyRules.HasMoreThanTwoDecimals(amount.Value))
        {
            Add(errors, field, "too_many_decimals");
        }
    }

    private static void ValidateConcept(Dictionary<string, string[]> errors, string? concept)
    {
        if (string.IsNullOrWhiteSpace(concept))
        {
            Add(errors, "concept", "required");
        }
        else if (concept.Trim().Length > ConceptMaxLength)
        {
            Add(errors, "concept", "max_length");
        }
    }

    private static void Add(Dictionary<string, string[]> errors, string field, string code)
    {
        errors[field] = errors.TryGetValue(field, out var existing)
            ? [.. existing, code]
            : [code];
    }
}
