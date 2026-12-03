using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;

namespace Asocia.Web.Api.Banking;

// Traduce a ProblemDetails las excepciones del módulo de banco. Los códigos
// del dominio salen como <modulo>.<codigo_en_snake_case> y no se traducen:
// React elige el texto.
//
// El traductor se asocia al grupo de rutas de banco con
// WithApiExceptionTranslator<BankingExceptionTranslator>(), así que las
// excepciones genéricas (KeyNotFoundException, InvalidOperationException y
// ArgumentException) solo se traducen en este módulo y no pisan las de
// Cuotas ni las de Caja, que usan los mismos tipos.
public sealed class BankingExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception)
    {
        switch (exception)
        {
            case BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }:
                return new ApiProblem(
                    StatusCodes.Status413PayloadTooLarge, BankingErrorCodes.RequestTooLarge);

            case BankAccountException account:
                return new ApiProblem(
                    BankingErrorCodes.StatusFor(account.Code),
                    BankingErrorCodes.For(account.Code));

            case ReconciliationException reconciliation:
                return new ApiProblem(
                    BankingErrorCodes.StatusFor(reconciliation.Code),
                    BankingErrorCodes.For(reconciliation.Code));

            case FeeOverpaymentException:
                return new ApiProblem(
                    StatusCodes.Status409Conflict, BankingErrorCodes.Overpayment);

            case FeeChargeOutsideMembershipException:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest, BankingErrorCodes.ChargeOutsideMembership);

            case BankStatementFormatException format:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest,
                    BankingErrorCodes.For(format.ErrorCode));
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
}
