using System.Globalization;
using Asocia.Core.Settings;
using Microsoft.AspNetCore.RateLimiting;

namespace Asocia.Web.Api.Public;

// Portada publica anonima. La cultura llega en la query (la aplica tambien
// RequestLocalization); si el texto de ese idioma esta vacio se devuelve el
// del otro, y si tampoco hay, null. React lo pinta como texto plano.
//
// El email y el telefono no viajan con la portada (los buscadores de spam
// los encontrarian). Se piden a mano con un boton al endpoint
// "/public/contact/reveal", que va limitado por IP. El grupo es propio y no
// usa el de ApiV1: la portada es anonima y el POST no cambia nada, asi que
// no lleva el filtro de antiforgery del grupo comun.
public static class PublicHomeEndpoints
{
    public static IEndpointRouteBuilder MapPublicHomeApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup(ApiRoutes.Prefix + "/public");
        api.AllowAnonymous();

        api.MapGet("/home", GetPublicHomeAsync)
            .WithName("PublicHomeGet")
            .WithTags("Public")
            .Produces<PublicHomeResponse>(StatusCodes.Status200OK);

        api.MapPost("/contact/reveal", RevealContactAsync)
            .RequireRateLimiting(PublicContactRateLimitPolicy.Name)
            .WithName("PublicContactReveal")
            .WithTags("Public")
            .Produces<PublicContactResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return endpoints;
    }

    private static async Task<IResult> GetPublicHomeAsync(
        string? culture,
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        var presentation = string.Equals(RequestedCulture(culture), "ca", StringComparison.Ordinal)
            ? FirstNonEmpty(association.PublicPresentationCa, association.PublicPresentationEs)
            : FirstNonEmpty(association.PublicPresentationEs, association.PublicPresentationCa);

        return Results.Ok(new PublicHomeResponse(
            association.Name,
            association.ShortName,
            !string.IsNullOrEmpty(association.LogoFileName),
            presentation,
            !string.IsNullOrWhiteSpace(association.ContactEmail),
            !string.IsNullOrWhiteSpace(association.PublicPhone),
            association.PublicAddress));
    }

    // POST y no GET: los rastreadores que solo siguen enlaces no llegan, y
    // la respuesta no se queda en ninguna cache. No lleva antiforgery
    // porque es anonimo y no cambia nada; el limite por IP frena el abuso.
    private static async Task<IResult> RevealContactAsync(
        HttpContext http,
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        http.Response.Headers.CacheControl = "no-store";
        if (!association.PublicHomeEnabled)
        {
            return ApiResults.NotFound(PublicErrorCodes.HomeDisabled);
        }

        return Results.Ok(new PublicContactResponse(
            EmptyToNull(association.ContactEmail),
            EmptyToNull(association.PublicPhone)));
    }

    // El proveedor de localizacion ya ha aplicado la query; se lee tambien
    // aqui para documentar la opcion y para no depender del orden. Cualquier
    // valor que no sea "ca" cae en castellano.
    private static string RequestedCulture(string? culture)
    {
        if (!string.IsNullOrWhiteSpace(culture))
        {
            return string.Equals(culture, "ca", StringComparison.OrdinalIgnoreCase) ? "ca" : "es";
        }

        return string.Equals(
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            "ca",
            StringComparison.OrdinalIgnoreCase)
            ? "ca"
            : "es";
    }

    private static string? FirstNonEmpty(string? preferred, string? fallback) =>
        string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
