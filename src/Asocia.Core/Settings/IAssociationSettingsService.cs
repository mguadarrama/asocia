namespace Asocia.Core.Settings;

// Motivos por los que no se puede guardar la configuración de la
// asociación. La página los traduce; el servicio nunca devuelve textos de
// interfaz.
public enum AssociationSettingsErrorCode
{
    NameRequired,
    NameTooLong,
    ShortNameTooLong,
    TaxIdTooLong,
    ContactEmailTooLong,
    ContactEmailInvalid,
    CultureInvalid,
    EntityKindInvalid,
    TimeZoneInvalid,
    AnonymizeAfterYearsInvalid,
    LogoTooBig,
    LogoInvalidType,
    PublicPresentationTooLong,
    PublicPhoneTooLong,
    PublicAddressTooLong,
}

public sealed class AssociationSettingsException(AssociationSettingsErrorCode code)
    : InvalidOperationException($"La configuración de la asociación no es válida: {code}.")
{
    public AssociationSettingsErrorCode Code { get; } = code;
}

// Una zona horaria para el desplegable. Europe/Madrid siempre sale la
// primera, aunque el sistema no la traiga en su lista.
public sealed record TimeZoneOption(string Id, string DisplayName);

// Configuración tal como la necesita la pantalla de ajustes, sin entidad de
// EF. Las zonas horarias van con ella para que la página no las construya.
public sealed record AssociationSettingsDetails(
    string Name,
    string? ShortName,
    string? TaxId,
    string? ContactEmail,
    EntityKind EntityKind,
    string DefaultCulture,
    string TimeZoneId,
    int? AnonymizeAfterYears,
    bool HasLogo,
    bool PublicHomeEnabled,
    string? PublicPresentationEs,
    string? PublicPresentationCa,
    string? PublicPhone,
    string? PublicAddress,
    IReadOnlyList<TimeZoneOption> TimeZones);

// Logo subido desde el formulario: los bytes ya leídos y el nombre original,
// porque la firma del fichero manda y hay que comprobar la extensión.
public sealed record AssociationLogoUpload(byte[] Content, string FileName);

// Datos del formulario de ajustes. El servicio recorta los textos, valida y
// guarda. Logo null = conservar el que hubiera. EntityKind null = conservar
// el tipo de entidad que ya tuviera la instalación. En la portada pública,
// null conserva el valor actual (el formulario de Asociación no la envía) y
// una cadena vacía borra el texto (el formulario de Portada sí la envía).
public sealed record AssociationSettingsUpdateCommand(
    string? Name,
    string? ShortName,
    string? TaxId,
    string? ContactEmail,
    string? DefaultCulture,
    string? TimeZoneId,
    int? AnonymizeAfterYears,
    AssociationLogoUpload? Logo,
    EntityKind? EntityKind = null,
    bool? PublicHomeEnabled = null,
    string? PublicPresentationEs = null,
    string? PublicPresentationCa = null,
    string? PublicPhone = null,
    string? PublicAddress = null);

// Lecturas y acciones de Ajustes → Asociación. La API usará lo mismo que la
// página Razor.
public interface IAssociationSettingsService
{
    // Configuración actual con la lista de zonas horarias del desplegable.
    Task<AssociationSettingsDetails> GetAsync(CancellationToken ct = default);

    // Valida y guarda. Los errores de negocio salen como
    // AssociationSettingsException con su código; el logo válido se escribe
    // en <DataPath>/uploads y se borra el anterior.
    Task SaveAsync(AssociationSettingsUpdateCommand command, CancellationToken ct = default);

    // Guarda solo el logo conservando el resto de ajustes. La API lo usa en
    // su endpoint de subida: el formulario de React manda el fichero aparte.
    // Reutiliza la validación y el borrado del anterior de SaveAsync.
    Task SaveLogoAsync(AssociationLogoUpload logo, CancellationToken ct = default);
}
