using Asocia.Core.Members;
using Microsoft.AspNetCore.Http;

namespace Asocia.Web.Api.Members;

// Excepciones con codigo del modulo de socios. Las de validacion con campo
// se convierten antes en el endpoint (validation.failed con errors), porque
// el contrato de ApiProblem no lleva la lista de errores. Aqui quedan las
// que no tienen campos: ficha inexistente, cuenta tecnica y anonimizacion.
public sealed class MembersExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception) => exception switch
    {
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => new(
            StatusCodes.Status413PayloadTooLarge, MemberErrorCodes.RequestTooLarge),
        MemberAnonymizationException anonymization => TranslateAnonymization(anonymization.Error),
        CapitalContributionException capital => TranslateCapital(capital.Code),
        KeyNotFoundException => new ApiProblem(
            StatusCodes.Status404NotFound, MemberErrorCodes.NotFound),
        MemberValidationException => new ApiProblem(
            StatusCodes.Status400BadRequest, ApiErrorCodes.ValidationFailed),
        _ => null,
    };

    private static ApiProblem TranslateCapital(CapitalErrorCode code) =>
        code switch
        {
            CapitalErrorCode.Disabled => new(
                StatusCodes.Status409Conflict, CapitalErrorCodes.Disabled),
            CapitalErrorCode.MemberNotFound => new(
                StatusCodes.Status404NotFound, MemberErrorCodes.NotFound),
            CapitalErrorCode.ContributionNotFound => new(
                StatusCodes.Status404NotFound, CapitalErrorCodes.NotFound),
            CapitalErrorCode.NegativeBalance => new(
                StatusCodes.Status409Conflict, CapitalErrorCodes.NegativeBalance),
            _ => new(
                StatusCodes.Status400BadRequest, CapitalErrorCodes.Invalid),
        };

    private static ApiProblem TranslateAnonymization(MemberAnonymizationError error) =>
        error switch
        {
            MemberAnonymizationError.NumberMismatch => new(
                StatusCodes.Status400BadRequest, MemberErrorCodes.ConfirmationMismatch),
            MemberAnonymizationError.RetentionNotElapsed => new(
                StatusCodes.Status409Conflict, MemberErrorCodes.RetentionNotElapsed),
            MemberAnonymizationError.NotLeft => new(
                StatusCodes.Status409Conflict, MemberErrorCodes.NotLeft),
            MemberAnonymizationError.AlreadyAnonymized => new(
                StatusCodes.Status409Conflict, MemberErrorCodes.AlreadyAnonymized),
            MemberAnonymizationError.NotAMember => new(
                StatusCodes.Status404NotFound, MemberErrorCodes.NotFound),
            MemberAnonymizationError.AdminNotFound
                or MemberAnonymizationError.AdminNotActive => new(
                    StatusCodes.Status409Conflict, MemberErrorCodes.AdminNotActive),
            _ => new(
                StatusCodes.Status400BadRequest, ApiErrorCodes.ValidationFailed),
        };
}
