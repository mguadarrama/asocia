using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Ledger;

// Códigos estables de error del libro de caja. Siguen el formato
// "<modulo>.<codigo_en_snake_case>" de docs/agentes/api.md y no se traducen:
// React decide el texto. Los que salen de un enum del dominio se construyen
// con For(), para que no haya dos listas que se puedan separar.
public static class LedgerErrorCodes
{
    private const string Prefix = "ledger.";

    // Cajas de efectivo
    public const string CashAccountNotFound = Prefix + "cash_account_not_found";
    public const string CashAccountNameRequired = Prefix + "cash_account_name_required";
    public const string CashAccountNameTooLong = Prefix + "cash_account_name_too_long";
    public const string CashAccountNameDuplicate = Prefix + "cash_account_name_duplicate";
    public const string CashAccountOpeningDateRequired =
        Prefix + "cash_account_opening_date_required";

    // Categorías
    public const string CategoryNotFound = Prefix + "category_not_found";
    public const string CategoryNameRequired = Prefix + "category_name_required";
    public const string CategoryNameTooLong = Prefix + "category_name_too_long";
    public const string CategoryNameDuplicate = Prefix + "category_name_duplicate";

    // Apuntes de caja
    public const string CashEntryNotFound = Prefix + "cash_entry_not_found";

    // Movimientos y reglas
    public const string TransactionNotFound = Prefix + "transaction_not_found";
    public const string TransactionNotClassifiable = Prefix + "transaction_not_classifiable";
    public const string CategoryInactive = Prefix + "category_inactive";
    public const string CategoryKindMismatch = Prefix + "category_kind_mismatch";
    public const string RuleNotFound = Prefix + "rule_not_found";

    // Conciliación con cuotas (los lanza el servicio de cuotas al cobrar en
    // efectivo)
    public const string Overpayment = Prefix + "overpayment";
    public const string ChargeOutsideMembership = Prefix + "charge_outside_membership";

    // Genéricos de una petición al módulo
    public const string AmountInvalid = Prefix + "amount_invalid";
    public const string InvalidData = Prefix + "invalid_data";
    public const string NotFound = Prefix + "not_found";
    public const string OperationNotAllowed = Prefix + "operation_not_allowed";

    // Exportación para la gestoría
    public const string ExportRangeInvalid = Prefix + "export_range_invalid";
    public const string ExportRangeTooLong = Prefix + "export_range_too_long";

    public static string For(CashAccountErrorCode code) => code switch
    {
        CashAccountErrorCode.NotFound => CashAccountNotFound,
        CashAccountErrorCode.NameRequired => CashAccountNameRequired,
        CashAccountErrorCode.NameTooLong => CashAccountNameTooLong,
        CashAccountErrorCode.NameDuplicate => CashAccountNameDuplicate,
        CashAccountErrorCode.OpeningDateRequired => CashAccountOpeningDateRequired,
        _ => InvalidData,
    };

    public static int StatusFor(CashAccountErrorCode code) => code switch
    {
        CashAccountErrorCode.NotFound => StatusCodes.Status404NotFound,
        CashAccountErrorCode.NameDuplicate => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    public static string For(LedgerCategoryErrorCode code) => code switch
    {
        LedgerCategoryErrorCode.NotFound => CategoryNotFound,
        LedgerCategoryErrorCode.NameRequired => CategoryNameRequired,
        LedgerCategoryErrorCode.NameTooLong => CategoryNameTooLong,
        LedgerCategoryErrorCode.NameDuplicate => CategoryNameDuplicate,
        _ => InvalidData,
    };

    public static int StatusFor(LedgerCategoryErrorCode code) => code switch
    {
        LedgerCategoryErrorCode.NotFound => StatusCodes.Status404NotFound,
        LedgerCategoryErrorCode.NameDuplicate => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    public static string For(LedgerExportErrorCode code) => code switch
    {
        LedgerExportErrorCode.InvalidRange => ExportRangeInvalid,
        LedgerExportErrorCode.RangeTooLong => ExportRangeTooLong,
        _ => InvalidData,
    };

    // El código del enum ya está en PascalCase y se pasa a snake_case.
    public static string For(CategorizationErrorCode code) =>
        Prefix + ToSnakeCase(code.ToString());

    // 404 para lo que no existe, 409 para un estado que ya no admite la
    // operación y 400 para el resto de validaciones.
    public static int StatusFor(CategorizationErrorCode code) => code switch
    {
        CategorizationErrorCode.TransactionNotFound
            or CategorizationErrorCode.CategoryNotFound
            or CategorizationErrorCode.RuleNotFound => StatusCodes.Status404NotFound,
        CategorizationErrorCode.TransactionNotClassifiable => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    private static string ToSnakeCase(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var current = value[i];
            if (char.IsUpper(current) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(current));
        }

        return builder.ToString();
    }
}
