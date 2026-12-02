namespace Asocia.Web.Api;

// Traduccion de una excepcion a una respuesta de error de la API.
// StatusCode es el HTTP; Code, el codigo estable de ApiErrorCodes.
public sealed record ApiProblem(int StatusCode, string Code, string? Detail = null);
