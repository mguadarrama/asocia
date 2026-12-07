namespace Asocia.Web.Api.Public;

// Codigos de error de la API publica de la portada. Igual que los de
// ApiErrorCodes, son estables y no se traducen: React elige el texto.
public static class PublicErrorCodes
{
    // La portada esta apagada en Ajustes: no hay contacto que revelar.
    public const string HomeDisabled = "public.home_disabled";

    // Demasiadas peticiones de contacto desde la misma IP.
    public const string RateLimited = "public.rate_limited";
}
