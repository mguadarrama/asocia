using System.Globalization;
using Asocia.Core.Settings;

namespace Asocia.Web.Api.Public;

// Portada publica anonima. La cultura llega en la query (la aplica tambien
// RequestLocalization); si el texto de ese idioma esta vacio se devuelve el
// del otro, y si tampoco hay, null. React lo pinta como texto plano.
public static class PublicHomeEndpoints
{
    public static RouteGroupBuilder MapPublicHomeApi(this RouteGroupBuilder api)
    {
        api.MapGet("/public/home", GetPublicHomeAsync)
            .AllowAnonymous()
            .WithName("PublicHomeGet")
            .WithTags("Public")
            .Produces<PublicHomeResponse>(StatusCodes.Status200OK);

        return api;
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
            association.ContactEmail,
            association.PublicPhone,
            association.PublicAddress));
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
}
