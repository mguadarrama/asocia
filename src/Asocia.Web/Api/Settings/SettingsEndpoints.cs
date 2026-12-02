using Asocia.Core.Settings;

namespace Asocia.Web.Api.Settings;

// Ajustes publicos: los necesita la pantalla de login y la cabecera de la
// app de React antes de que haya sesion.
public static class SettingsEndpoints
{
    public static RouteGroupBuilder MapSettingsApi(this RouteGroupBuilder api)
    {
        api.MapGet("/settings/public", GetPublicSettingsAsync)
            .AllowAnonymous()
            .WithName("SettingsPublicGet")
            .WithTags("Settings")
            .Produces<PublicSettingsResponse>(StatusCodes.Status200OK);

        return api;
    }

    private static async Task<IResult> GetPublicSettingsAsync(
        IAssociationSettingsProvider settings,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        var culture = string.Equals(association.DefaultCulture, "ca", StringComparison.Ordinal)
            ? AssociationCulture.ca
            : AssociationCulture.es;

        return Results.Ok(
            new PublicSettingsResponse(
                association.Name,
                association.ShortName,
                culture,
                !string.IsNullOrEmpty(association.LogoFileName)));
    }
}
