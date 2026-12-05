using Asocia.Core.Settings;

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

// Ajustes completos de la asociacion, tal como los edita el administrador.
// Las zonas horarias van con la respuesta para que React pinte el
// desplegable sin una segunda llamada.
public sealed record SettingsResponse(
    string Name,
    string? ShortName,
    string? TaxId,
    string? ContactEmail,
    EntityKind EntityKind,
    AssociationCulture DefaultCulture,
    string TimeZoneId,
    int? AnonymizeAfterYears,
    bool HasLogo,
    bool PublicHomeEnabled,
    string? PublicPresentationEs,
    string? PublicPresentationCa,
    string? PublicPhone,
    string? PublicAddress,
    IReadOnlyList<TimeZoneResponse> TimeZones);

public sealed record TimeZoneResponse(string Id, string DisplayName);

// Estado del buzon de justificantes para Ajustes (solo Admin). State es
// Disabled, Working o Error; LastErrorCode es un codigo estable, no una
// frase. La hora de la ultima lectura es la de la ultima vuelta correcta.
public sealed record InboxStatusResponse(
    bool Enabled,
    string State,
    DateTime? LastReadAtUtc,
    string? LastErrorCode,
    DateTime? LastErrorAtUtc);

// Cuerpo del guardado. Los textos son opcionales para poder devolver
// validation.failed por campo (el servicio los revalida igualmente).
public sealed record SettingsUpdateRequest(
    string? Name,
    string? ShortName,
    string? TaxId,
    string? ContactEmail,
    string? DefaultCulture,
    string? TimeZoneId,
    int? AnonymizeAfterYears,
    EntityKind? EntityKind = null,
    // Null conserva lo que hubiera: el formulario de Asociación no edita la
    // portada. El formulario de Portada los envía siempre.
    bool? PublicHomeEnabled = null,
    string? PublicPresentationEs = null,
    string? PublicPresentationCa = null,
    string? PublicPhone = null,
    string? PublicAddress = null);

// Subida del logo: multipart/form-data con el campo "logo". Se acepta el
// mismo PNG, JPEG o SVG de 1 MB como maximo que en la pagina. Es una clase
// con propiedad asignable porque el binder de formularios de Minimal APIs
// necesita construirse sin parametros.
public sealed class LogoUploadRequest
{
    public IFormFile Logo { get; set; } = null!;
}

internal static class SettingsMapper
{
    public static SettingsResponse ToResponse(AssociationSettingsDetails details) =>
        new(
            details.Name,
            details.ShortName,
            details.TaxId,
            details.ContactEmail,
            details.EntityKind,
            string.Equals(details.DefaultCulture, "ca", StringComparison.Ordinal)
                ? AssociationCulture.ca
                : AssociationCulture.es,
            details.TimeZoneId,
            details.AnonymizeAfterYears,
            details.HasLogo,
            details.PublicHomeEnabled,
            details.PublicPresentationEs,
            details.PublicPresentationCa,
            details.PublicPhone,
            details.PublicAddress,
            details.TimeZones
                .Select(zone => new TimeZoneResponse(zone.Id, zone.DisplayName))
                .ToList());
}
