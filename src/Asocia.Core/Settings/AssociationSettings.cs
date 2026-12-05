namespace Asocia.Core.Settings;

// Fila unica de configuracion de la asociacion (Id = 1).
// La crea la tarea 010 si no existe.
public sealed class AssociationSettings
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? ShortName { get; set; }

    public string? TaxId { get; set; }

    public string? ContactEmail { get; set; }

    public string? LogoFileName { get; set; }

    // Tipo de entidad: decide que modulos se activan. Por defecto, una
    // asociacion; una cooperativa activa, por ejemplo, el capital social.
    public EntityKind EntityKind { get; set; } = EntityKind.Association;

    public string DefaultCulture { get; set; } = "es";

    public string TimeZoneId { get; set; } = "Europe/Madrid";

    // Años que se conservan los datos personales de un exsocio antes de
    // proponer su anonimización. Null = plazo desactivado. Nunca se
    // anonimiza nada automáticamente: solo se listan los candidatos.
    public int? AnonymizeAfterYears { get; set; }

    // Aviso de privacidad propio de la asociación, en texto plano con
    // párrafos separados por una línea en blanco. Null o vacío = se usa el
    // texto por defecto de los recursos. Nunca se interpreta como HTML.
    public string? PrivacyNotice { get; set; }

    // Portada pública en "/". Apagada, "/" lleva directamente a la
    // intranet, como antes de la tarea 254. El texto va en texto plano por
    // idioma y, si falta uno, la API pública devuelve el otro.
    public bool PublicHomeEnabled { get; set; } = true;

    public string? PublicPresentationEs { get; set; }

    public string? PublicPresentationCa { get; set; }

    // Datos de contacto opcionales de la portada. El email es el
    // ContactEmail de la asociación; no se duplica.
    public string? PublicPhone { get; set; }

    public string? PublicAddress { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
