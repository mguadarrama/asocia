using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;

namespace Asocia.Web.Api.Banking;

// Códigos estables de error del módulo de banco. Siguen el formato
// "<modulo>.<codigo_en_snake_case>" de docs/agentes/api.md y no se traducen:
// React decide el texto. Los que salen de un ReconciliationErrorCode se
// construyen con For(), para que no haya dos listas que se puedan separar.
public static class BankingErrorCodes
{
    private const string Prefix = "banking.";

    // Cuentas
    public const string AccountNotFound = Prefix + "account_not_found";
    public const string NameRequired = Prefix + "name_required";
    public const string NameTooLong = Prefix + "name_too_long";

    // Extractos
    public const string AccountRequired = Prefix + "account_required";
    public const string StatementNotRecognized = Prefix + "statement_not_recognized";
    public const string StatementMissingColumn = Prefix + "statement_missing_column";
    public const string StatementInvalidDate = Prefix + "statement_invalid_date";
    public const string StatementInvalidAmount = Prefix + "statement_invalid_amount";
    public const string StatementEmpty = Prefix + "statement_empty";
    public const string StatementInvalid = Prefix + "statement_invalid";

    // Conciliación
    public const string Overpayment = Prefix + "overpayment";
    public const string ChargeOutsideMembership = Prefix + "charge_outside_membership";

    // Genéricos de una petición al módulo
    public const string AmountInvalid = Prefix + "amount_invalid";
    public const string NotFound = Prefix + "not_found";
    public const string OperationNotAllowed = Prefix + "operation_not_allowed";

    // Código común de la API (no lleva prefijo de módulo): el cuerpo de la
    // petición supera el límite del endpoint.
    public const string RequestTooLarge = "request.too_large";

    public static string For(BankAccountErrorCode code) => code switch
    {
        BankAccountErrorCode.AccountNotFound => AccountNotFound,
        BankAccountErrorCode.NameRequired => NameRequired,
        BankAccountErrorCode.NameTooLong => NameTooLong,
        _ => OperationNotAllowed,
    };

    public static int StatusFor(BankAccountErrorCode code) => code switch
    {
        BankAccountErrorCode.AccountNotFound => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status400BadRequest,
    };

    public static string For(BankStatementErrorCode code) => code switch
    {
        BankStatementErrorCode.NotRecognized => StatementNotRecognized,
        BankStatementErrorCode.MissingColumn => StatementMissingColumn,
        BankStatementErrorCode.InvalidDate => StatementInvalidDate,
        BankStatementErrorCode.InvalidAmount => StatementInvalidAmount,
        BankStatementErrorCode.EmptyStatement => StatementEmpty,
        _ => StatementInvalid,
    };

    // El código del enum ya está en PascalCase y se pasa a snake_case.
    public static string For(ReconciliationErrorCode code) =>
        Prefix + ToSnakeCase(code.ToString());

    // 404 para lo que no existe, 409 para un estado que ya no admite la
    // operación y 400 para el resto de validaciones (importe que no cuadra,
    // deuda de otro socio, deuda anulada, ya pagada...).
    public static int StatusFor(ReconciliationErrorCode code) => code switch
    {
        ReconciliationErrorCode.TransactionNotFound
            or ReconciliationErrorCode.MemberNotFound
            or ReconciliationErrorCode.ChargeNotFound => StatusCodes.Status404NotFound,
        ReconciliationErrorCode.TransactionAlreadyReviewed
            or ReconciliationErrorCode.AlreadyCategorized => StatusCodes.Status409Conflict,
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
