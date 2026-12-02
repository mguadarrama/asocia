namespace Asocia.Web.Api;

// Codigos estables de error de la API. Van en ingles, con puntos, y nunca
// se traducen: el cliente React decide el texto que muestra al socio.
// Anadir un codigo aqui es un cambio de contrato: documentalo en
// docs/agentes/api.md.
public static class ApiErrorCodes
{
    public const string AuthRequired = "auth.required";
    public const string AuthForbidden = "auth.forbidden";
    public const string AuthLinkInvalid = "auth.link_invalid";
    public const string AuthRateLimited = "auth.rate_limited";
    public const string ValidationFailed = "validation.failed";
    public const string CsrfInvalid = "csrf.invalid";
    public const string RequestInvalid = "request.invalid";
    public const string InternalError = "internal.error";
}
