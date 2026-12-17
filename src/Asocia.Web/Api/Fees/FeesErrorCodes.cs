using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Codigos estables de error del modulo de cuotas. Siguen el formato
// "<modulo>.<codigo_en_snake_case>" de docs/agentes/api.md y no se traducen:
// React decide el texto. Los que salen de un FeeRuleCode se construyen con
// For(FeeRuleCode), para que no haya dos listas que se puedan separar.
public static class FeesErrorCodes
{
    private const string Prefix = "fees.";

    // Cuotas
    public const string ChargeNotFound = Prefix + "charge_not_found";
    public const string ChargeAlreadyCancelled = Prefix + "charge_already_cancelled";
    public const string PaymentNotFound = Prefix + "payment_not_found";
    public const string Overpayment = Prefix + "overpayment";
    public const string BankPayment = Prefix + "bank_payment";
    public const string CashPayment = Prefix + "cash_payment";
    public const string ChargeOutsideMembership = Prefix + "charge_outside_membership";
    public const string ReconciliationNotAvailable = Prefix + "reconciliation_not_available";
    public const string AmountInvalid = Prefix + "amount_invalid";
    public const string OperationNotAllowed = Prefix + "operation_not_allowed";
    public const string NotFound = Prefix + "not_found";

    // Tipos de cuota
    public const string TypeNotFound = Prefix + "type_not_found";

    // Recibos
    public const string ReceiptNotFound = Prefix + "receipt_not_found";
    public const string ReceiptAlreadyCancelled = Prefix + "receipt_already_cancelled";

    // Codigos que vienen de las reglas del dominio (FeeRuleCode). El nombre
    // del enum ya esta en PascalCase y se pasa a snake_case.
    public static string For(FeeRuleCode code) => Prefix + ToSnakeCase(code.ToString());

    public static int StatusFor(FeeRuleCode code) => code switch
    {
        FeeRuleCode.MemberNotFound
            or FeeRuleCode.FeeTypeNotFound
            or FeeRuleCode.TypeNotFound => StatusCodes.Status404NotFound,
        FeeRuleCode.TypeHasCharges
            or FeeRuleCode.ChargeHasPayments => StatusCodes.Status409Conflict,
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
