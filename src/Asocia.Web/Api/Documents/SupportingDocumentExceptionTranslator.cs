using Asocia.Core.Ledger;

namespace Asocia.Web.Api.Documents;

// Traduce los errores del dominio de justificantes. Solo se asocia a su grupo
// de rutas: no toca los codigos de caja ni de banco.
public sealed class SupportingDocumentExceptionTranslator : IApiExceptionTranslator
{
    public ApiProblem? Translate(Exception exception) =>
        exception is SupportingDocumentException supporting
            ? new ApiProblem(StatusFor(supporting.Code), SupportingDocumentErrorCodes.For(supporting.Code))
            : null;

    private static int StatusFor(SupportingDocumentErrorCode code) => code switch
    {
        SupportingDocumentErrorCode.NotFound => StatusCodes.Status404NotFound,
        SupportingDocumentErrorCode.TargetNotFound => StatusCodes.Status404NotFound,
        SupportingDocumentErrorCode.TooLarge => StatusCodes.Status413PayloadTooLarge,
        _ => StatusCodes.Status400BadRequest,
    };
}
