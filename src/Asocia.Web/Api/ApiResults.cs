using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Asocia.Web.Api;

// Helpers para que los endpoints devuelvan errores con codigo sin repetir
// el armado del ProblemDetails. Las frases no se traducen: React usa el
// codigo para elegir el texto.
public static class ApiResults
{
    public static IResult Problem(int statusCode, string code) =>
        Results.Problem(
            title: ReasonPhrases.GetReasonPhrase(statusCode),
            statusCode: statusCode,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult NotFound(string code) => Problem(StatusCodes.Status404NotFound, code);

    public static IResult Conflict(string code) => Problem(StatusCodes.Status409Conflict, code);

    public static IResult Forbidden(string code) => Problem(StatusCodes.Status403Forbidden, code);

    public static IResult Unauthorized(string code) => Problem(StatusCodes.Status401Unauthorized, code);

    public static IResult RateLimited(string code) => Problem(StatusCodes.Status429TooManyRequests, code);

    // Errores por campo: las claves van en camelCase y cada valor es la
    // lista de codigos de ese campo ("required", "email", "max_length"...).
    public static IResult Validation(IReadOnlyDictionary<string, string[]> errors) =>
        Results.Problem(
            title: ReasonPhrases.GetReasonPhrase(StatusCodes.Status400BadRequest),
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = ApiErrorCodes.ValidationFailed,
                ["errors"] = errors,
            });
}
