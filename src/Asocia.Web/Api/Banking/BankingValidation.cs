using System.Globalization;

namespace Asocia.Web.Api.Banking;

// Validación de la forma de la entrada, antes de llamar al servicio. Devuelve
// códigos por campo en camelCase (required, max_length, invalid_date...),
// nunca frases. Las reglas de negocio (cuenta que no existe, deuda de otro
// socio, pago de más...) las sigue lanzando el servicio.
internal static class BankingValidation
{
    public const int AccountNameMaxLength = 100;

    public static Dictionary<string, string[]> ValidateRename(BankAccountRenameRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            Add(errors, "displayName", "required");
        }
        else if (request.DisplayName.Trim().Length > AccountNameMaxLength)
        {
            Add(errors, "displayName", "max_length");
        }

        return errors;
    }

    // Las fechas de un formulario multipart llegan como texto. Solo se
    // acepta el mismo formato que el resto de la API: "yyyy-MM-dd".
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

    public static Dictionary<string, string[]> ValidateConfirm(ReconcileConfirmRequest request)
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

        return errors;
    }

    public static void Add(Dictionary<string, string[]> errors, string field, string code)
    {
        errors[field] = errors.TryGetValue(field, out var existing)
            ? [.. existing, code]
            : [code];
    }
}
