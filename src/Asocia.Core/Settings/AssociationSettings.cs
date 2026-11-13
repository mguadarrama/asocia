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

    public string DefaultCulture { get; set; } = "es";

    public string TimeZoneId { get; set; } = "Europe/Madrid";

    public DateTime UpdatedAtUtc { get; set; }
}
