using Asocia.Core.Members;
using Asocia.Core.Settings;

namespace Asocia.Web.Api.Settings;

// Traduce las excepciones con codigo del modulo a ProblemDetails. No cambia
// las excepciones de los servicios. Los
// codigos estan en SettingsErrorCodes.
public sealed class SettingsExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception) => exception switch
    {
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
            new ApiProblem(
                StatusCodes.Status413PayloadTooLarge, SettingsErrorCodes.RequestTooLarge),
        AssociationSettingsException settings => Association(settings.Code),
        PrivacySettingsException privacy => Privacy(privacy),
        MemberAnonymizationException anonymization => Anonymization(anonymization.Error),
        KeyNotFoundException => new ApiProblem(
            StatusCodes.Status404NotFound, SettingsErrorCodes.MemberNotFound),
        _ => null,
    };

    private static ApiProblem Association(AssociationSettingsErrorCode code) =>
        code switch
        {
            AssociationSettingsErrorCode.NameRequired =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.NameRequired),
            AssociationSettingsErrorCode.NameTooLong =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.NameTooLong),
            AssociationSettingsErrorCode.ShortNameTooLong =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.ShortNameTooLong),
            AssociationSettingsErrorCode.TaxIdTooLong =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.TaxIdTooLong),
            AssociationSettingsErrorCode.ContactEmailTooLong =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.ContactEmailTooLong),
            AssociationSettingsErrorCode.ContactEmailInvalid =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.ContactEmailInvalid),
            AssociationSettingsErrorCode.CultureInvalid =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.CultureInvalid),
            AssociationSettingsErrorCode.EntityKindInvalid =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.EntityKindInvalid),
            AssociationSettingsErrorCode.TimeZoneInvalid =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.TimeZoneInvalid),
            AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid =>
                new ApiProblem(
                    StatusCodes.Status400BadRequest,
                    SettingsErrorCodes.AnonymizeAfterYearsInvalid),
            AssociationSettingsErrorCode.LogoTooBig =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.LogoTooBig),
            AssociationSettingsErrorCode.LogoInvalidType =>
                new ApiProblem(StatusCodes.Status400BadRequest, SettingsErrorCodes.LogoInvalidType),
            _ => new ApiProblem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };

    // ConfirmationMismatch lleva en Detail el valor que habia que escribir
    // (el numero de socio o la cantidad de candidatos): es un dato plano, no
    // una frase traducida, y React lo usa para componer el aviso.
    private static ApiProblem Privacy(PrivacySettingsException exception) =>
        exception.Code switch
        {
            PrivacySettingsErrorCode.MemberNotFound => new ApiProblem(
                StatusCodes.Status404NotFound, SettingsErrorCodes.MemberNotFound),
            PrivacySettingsErrorCode.ConfirmationMismatch => new ApiProblem(
                StatusCodes.Status400BadRequest,
                SettingsErrorCodes.ConfirmationMismatch,
                exception.Expected),
            PrivacySettingsErrorCode.NoticeTooLong => new ApiProblem(
                StatusCodes.Status400BadRequest, SettingsErrorCodes.PrivacyNoticeTooLong),
            _ => new ApiProblem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };

    private static ApiProblem Anonymization(MemberAnonymizationError error) =>
        error switch
        {
            MemberAnonymizationError.NumberMismatch => new ApiProblem(
                StatusCodes.Status400BadRequest, SettingsErrorCodes.ConfirmationMismatch),
            MemberAnonymizationError.NotLeft => new ApiProblem(
                StatusCodes.Status409Conflict, SettingsErrorCodes.MemberNotLeft),
            MemberAnonymizationError.AlreadyAnonymized => new ApiProblem(
                StatusCodes.Status409Conflict, SettingsErrorCodes.MemberAlreadyAnonymized),
            MemberAnonymizationError.AdminNotFound or MemberAnonymizationError.AdminNotActive =>
                new ApiProblem(
                    StatusCodes.Status409Conflict,
                    SettingsErrorCodes.AnonymizationAdminInvalid),
            MemberAnonymizationError.NotAMember => new ApiProblem(
                StatusCodes.Status409Conflict, SettingsErrorCodes.NotAMember),
            MemberAnonymizationError.RetentionNotElapsed => new ApiProblem(
                StatusCodes.Status409Conflict, SettingsErrorCodes.RetentionNotElapsed),
            _ => new ApiProblem(
                StatusCodes.Status500InternalServerError, ApiErrorCodes.InternalError),
        };
}
