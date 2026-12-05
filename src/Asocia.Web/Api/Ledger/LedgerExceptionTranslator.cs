using Asocia.Core.Fees;
using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Ledger;

// Traduce a ProblemDetails las excepciones del módulo de libro de caja. Los
// códigos del dominio salen como <modulo>.<codigo_en_snake_case> y no se
// traducen: React elige el texto.
//
// El traductor se asocia al grupo de rutas del módulo con
// WithApiExceptionTranslator<LedgerExceptionTranslator>(), así que las
// excepciones genéricas (KeyNotFoundException, InvalidOperationException y
// ArgumentException) solo se traducen aquí y no pisan las de Cuotas ni las de
// Banco, que usan los mismos tipos. CashAccountException y
// LedgerCategoryException heredan de InvalidOperationException: sus casos van
// primero para que conserven su código.
public sealed class LedgerExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception)
    {
        switch (exception)
        {
            case CashAccountException account:
                return new ApiProblem(
                    LedgerErrorCodes.StatusFor(account.Code),
                    LedgerErrorCodes.For(account.Code));

            case LedgerCategoryException category:
                return new ApiProblem(
                    LedgerErrorCodes.StatusFor(category.Code),
                    LedgerErrorCodes.For(category.Code));

            case CategorizationException categorization:
                return new ApiProblem(
                    LedgerErrorCodes.StatusFor(categorization.Code),
                    LedgerErrorCodes.For(categorization.Code));

            // La exportación para la gestoría: un rango al revés o de más de
            // dos años es un 400 con su código propio.
            case LedgerExportException export:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest, LedgerErrorCodes.For(export.Code));

            // Cobrar una cuota en efectivo puede dar los errores del módulo de
            // cuotas: en una ruta de caja el código tiene que ser ledger.*.
            case FeeOverpaymentException:
                return new ApiProblem(
                    StatusCodes.Status409Conflict, LedgerErrorCodes.Overpayment);

            case FeeChargeOutsideMembershipException:
                return new ApiProblem(
                    StatusCodes.Status400BadRequest, LedgerErrorCodes.ChargeOutsideMembership);
        }

        return exception switch
        {
            ArgumentException => new ApiProblem(
                StatusCodes.Status400BadRequest, LedgerErrorCodes.InvalidData),
            KeyNotFoundException => new ApiProblem(
                StatusCodes.Status404NotFound, LedgerErrorCodes.NotFound),
            InvalidOperationException => new ApiProblem(
                StatusCodes.Status409Conflict, LedgerErrorCodes.OperationNotAllowed),
            _ => null,
        };
    }
}
