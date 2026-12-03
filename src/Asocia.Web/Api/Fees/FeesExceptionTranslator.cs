using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Traduce a ProblemDetails las excepciones del modulo de cuotas. Los codigos
// del dominio salen de FeeRuleCode (<modulo>.<codigo_en_snake_case>) y no se
// traducen: React elige el texto.
//
// Las excepciones genericas (KeyNotFoundException, InvalidOperationException
// y ArgumentException) se traducen solo cuando la peticion va a una ruta de
// este modulo. Asi no se pisan las de otros modulos que usan los mismos
// tipos (Caja y Banco tambien lanzan ArgumentException con el importe).
public sealed class FeesExceptionTranslator(IHttpContextAccessor http) : IApiExceptionTranslator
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

        if (!IsFeesRequest())
        {
            return null;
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

    private bool IsFeesRequest()
    {
        var path = http.HttpContext?.Request.Path ?? default;
        return path.StartsWithSegments("/api/v1/fee-types")
            || path.StartsWithSegments("/api/v1/fee-charges")
            || path.StartsWithSegments("/api/v1/me/fees");
    }
}
