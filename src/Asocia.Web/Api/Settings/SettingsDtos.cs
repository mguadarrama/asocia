namespace Asocia.Web.Api.Settings;

// Lo unico de los ajustes que necesita quien no ha entrado: el nombre de
// la asociacion, su idioma por defecto y si hay logo. Nada de datos
// internos ni de contacto.
public sealed record PublicSettingsResponse(
    string AssociationName,
    string? ShortName,
    AssociationCulture DefaultCulture,
    bool HasLogo);

// Los valores viajan como "es" y "ca" (no "Spanish"/"Catalan") porque son
// los que usan React y los ficheros de traduccion.
public enum AssociationCulture
{
    es,
    ca,
}
