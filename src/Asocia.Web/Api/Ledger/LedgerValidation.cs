using System.Globalization;
using Asocia.Core.Fees;

namespace Asocia.Web.Api.Ledger;

// Validación de la forma de la entrada, antes de llamar al servicio. Devuelve
// códigos por campo en camelCase (required, max_length, invalid_date...),
// nunca frases. Las reglas de negocio (caja desactivada, categoría del tipo
// equivocado, cobro de más...) las siguen lanzando los servicios.
internal static class LedgerValidation
{
    // Mismos límites que los servicios (CashAccountService, LedgerCategoryService
    // y CashBookService).
    public const int AccountNameMaxLength = 100;
    public const int CategoryNameMaxLength = 100;
    public const int DescriptionMaxLength = 300;

    public static Dictionary<string, string[]> ValidateCashAccount(CashAccountRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateName(errors, request.Name, "name", AccountNameMaxLength);

        if (request.OpeningBalance is null)
        {
            Add(errors, "openingBalance", "required");
        }
        else if (MoneyRules.HasMoreThanTwoDecimals(request.OpeningBalance.Value))
        {
            Add(errors, "openingBalance", "money_decimals");
        }

        if (request.OpeningDate is null)
        {
            Add(errors, "openingDate", "required");
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateCategoryCreate(
        LedgerCategoryCreateRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateName(errors, request.Name, "name", CategoryNameMaxLength);
        if (request.Kind is null)
        {
            Add(errors, "kind", "required");
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateCategoryUpdate(
        LedgerCategoryUpdateRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateName(errors, request.Name, "name", CategoryNameMaxLength);
        return errors;
    }

    public static Dictionary<string, string[]> ValidateCashEntryCreate(
        CashEntryCreateRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateCashAccountId(errors, request.CashAccountId);
        ValidateDate(errors, request.Date, "date");
        ValidateDescription(errors, request.Description);
        ValidateAmount(errors, request.Amount, "amount", allowZero: false);
        return errors;
    }

    public static Dictionary<string, string[]> ValidateCashEntryUpdate(
        CashEntryUpdateRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateDate(errors, request.Date, "date");
        ValidateDescription(errors, request.Description);
        ValidateAmount(errors, request.Amount, "amount", allowZero: false);
        return errors;
    }

    public static Dictionary<string, string[]> ValidateFeePayment(
        CashFeePaymentRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.MemberId is null)
        {
            Add(errors, "memberId", "required");
        }
        else if (request.MemberId <= 0)
        {
            Add(errors, "memberId", "invalid");
        }

        ValidateCashAccountId(errors, request.CashAccountId);

        if (request.Month is null)
        {
            Add(errors, "month", "required");
        }

        ValidateAmount(errors, request.Amount, "amount", allowZero: false);

        return errors;
    }

    public static Dictionary<string, string[]> ValidateCategoryId(int? categoryId, string field)
    {
        var errors = new Dictionary<string, string[]>();
        if (categoryId is null)
        {
            Add(errors, field, "required");
        }
        else if (categoryId <= 0)
        {
            Add(errors, field, "invalid");
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidatePaging(int? accountId, int? pageNumber)
    {
        var errors = new Dictionary<string, string[]>();
        if (accountId is <= 0)
        {
            Add(errors, "accountId", "invalid");
        }

        if (pageNumber is < 1)
        {
            Add(errors, "pageNumber", "min");
        }

        return errors;
    }

    // Las fechas de un formulario multipart o de la query llegan como texto.
    // Se acepta el formato de la API: "yyyy-MM-dd".
    public static bool TryParseDate(string? value, out DateOnly? date)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            date = null;
            return true;
        }

        if (DateOnly.TryParseExact(
            value.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            date = parsed;
            return true;
        }

        date = null;
        return false;
    }

    // El filtro de mes de Caja admite "yyyy-MM" (como la página) y también una
    // fecha "yyyy-MM-dd", que se normaliza al primer día del mes.
    public static bool TryParseMonth(string? value, out DateOnly? month)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            month = null;
            return true;
        }

        var text = value.Trim();
        if (RecurringFeeCalendar.TryParseConcept(text, out var concept))
        {
            month = concept;
            return true;
        }

        if (TryParseDate(text, out var date) && date is not null)
        {
            month = RecurringFeeCalendar.FirstOfMonth(date.Value);
            return true;
        }

        month = null;
        return false;
    }

    public static void Add(
        Dictionary<string, string[]> errors, string field, string code) =>
        errors[field] = errors.TryGetValue(field, out var existing)
            ? [.. existing, code]
            : [code];

    private static void ValidateName(
        Dictionary<string, string[]> errors, string? name, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            Add(errors, field, "required");
        }
        else if (name.Trim().Length > maxLength)
        {
            Add(errors, field, "max_length");
        }
    }

    private static void ValidateDescription(
        Dictionary<string, string[]> errors, string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            Add(errors, "description", "required");
        }
        else if (description.Trim().Length > DescriptionMaxLength)
        {
            Add(errors, "description", "max_length");
        }
    }

    private static void ValidateCashAccountId(
        Dictionary<string, string[]> errors, int? cashAccountId)
    {
        if (cashAccountId is null)
        {
            Add(errors, "cashAccountId", "required");
        }
        else if (cashAccountId <= 0)
        {
            Add(errors, "cashAccountId", "invalid");
        }
    }

    private static void ValidateDate(
        Dictionary<string, string[]> errors, DateOnly? date, string field)
    {
        if (date is null || date == default)
        {
            Add(errors, field, "required");
        }
    }

    private static void ValidateAmount(
        Dictionary<string, string[]> errors, decimal? amount, string field, bool allowZero)
    {
        if (amount is null)
        {
            Add(errors, field, "required");
            return;
        }

        if (!allowZero && amount.Value == 0)
        {
            Add(errors, field, "invalid");
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount.Value))
        {
            Add(errors, field, "money_decimals");
        }
    }
}
