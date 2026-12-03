using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;

namespace Asocia.Web.Api.Banking;

// Traduce a ProblemDetails las excepciones del módulo de banco. Los códigos
// del dominio salen como <modulo>.<codigo_en_snake_case> y no se traducen:
// React elige el texto.
//
// Las excepciones genéricas (KeyNotFoundException, InvalidOperationException
// y ArgumentException) se traducen solo cuando la petición va a una ruta de
// este módulo. Así no se pisan las de Cuotas ni las de Caja, que usan los
// mismos tipos.
public sealed class BankingExceptionTranslator(IHttpContextAccessor http) : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception)
    {
        switch (exception)
        {
            case BankAccountException account:
                return new ApiProblem(
                    BankingErrorCodes.StatusFor(account.Code),
                    BankingErrorCodes.For(account.Code));

            case ReconciliationException reconciliation:
                return new ApiProblem(
                    BankingErrorCodes.StatusFor(reconciliation.Code),
                    BankingErrorCodes.For(reconciliation.Code));

            case FeeOverpaymentException when IsBankingRequest():
                return new ApiProblem(
                    StatusCodes.Status409Conflict, BankingErrorCodes.Overpayment);

            case FeeChargeOutsideMembershipException when IsBankingRequest():
                return new ApiProblem(
                    StatusCodes.Status400BadRequest, BankingErrorCodes.ChargeOutsideMembership);

            case BankStatementFormatException format:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest,
                    BankingErrorCodes.For(format.ErrorCode));
        }

        if (!IsBankingRequest())
        {
            return null;
        }

        return exception switch
        {
            ArgumentException => new ApiProblem(
                StatusCodes.Status400BadRequest, BankingErrorCodes.AmountInvalid),
            KeyNotFoundException => new ApiProblem(
                StatusCodes.Status404NotFound, BankingErrorCodes.NotFound),
            InvalidOperationException => new ApiProblem(
                StatusCodes.Status409Conflict, BankingErrorCodes.OperationNotAllowed),
            _ => null,
        };
    }

    private bool IsBankingRequest()
    {
        var path = http.HttpContext?.Request.Path ?? default;
        return path.StartsWithSegments("/api/v1/bank-accounts")
            || path.StartsWithSegments("/api/v1/bank-statements")
            || path.StartsWithSegments("/api/v1/bank-movements")
            || path.StartsWithSegments("/api/v1/reconciliation");
    }
}
