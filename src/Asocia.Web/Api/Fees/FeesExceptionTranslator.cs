using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Traduce a ProblemDetails las excepciones del modulo de cuotas. Los codigos
// del dominio salen de FeeRuleCode (<modulo>.<codigo_en_snake_case>) y no se
// traducen: React elige el texto.
//
// El traductor se asocia al grupo de rutas de cuotas con
// WithApiExceptionTranslator<FeesExceptionTranslator>(), asi que las
// excepciones genericas (KeyNotFoundException, InvalidOperationException y
// ArgumentException) solo se traducen en este modulo y no pisan las de
// otros que tambien las lanzan (Caja y Banco).
public sealed class FeesExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception)
    {
        switch (exception)
        {
            case FeeValidationException validation:
                return new ApiProblem(
                    FeesErrorCodes.StatusFor(validation.Code),
                    FeesErrorCodes.For(validation.Code));

            case FeeOverpaymentException:
                return new ApiProblem(
                    StatusCodes.Status409Conflict, FeesErrorCodes.Overpayment);

            case BankPaymentRemovalException:
                return new ApiProblem(
                    StatusCodes.Status409Conflict, FeesErrorCodes.BankPayment);

            case CashPaymentRemovalException:
                return new ApiProblem(
                    StatusCodes.Status409Conflict, FeesErrorCodes.CashPayment);

            case FeeChargeOutsideMembershipException:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest, FeesErrorCodes.ChargeOutsideMembership);
        }

        return exception switch
        {
            ArgumentException => new ApiProblem(
                StatusCodes.Status400BadRequest, FeesErrorCodes.AmountInvalid),
            KeyNotFoundException => new ApiProblem(
                StatusCodes.Status404NotFound, FeesErrorCodes.NotFound),
            InvalidOperationException => new ApiProblem(
                StatusCodes.Status409Conflict, FeesErrorCodes.OperationNotAllowed),
            _ => null,
        };
    }
}
