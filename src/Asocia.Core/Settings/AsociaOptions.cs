namespace Asocia.Core.Settings;

// Opciones de la seccion "Asocia" de la configuracion.
// La tarea 010 las movera a la base de datos cuando toque.
public sealed class AsociaOptions
{
    public const string SectionName = "Asocia";
    public static readonly AsociaOptions Defaults = new();

    public string DataPath { get; set; } = "/data";
    public string DefaultCulture { get; set; } = "es";

    // Zona horaria de la asociación para mostrar los instantes *Utc.
    // IANA en Linux y Windows (.NET 10 acepta IANA en ambos).
    public string TimeZone { get; set; } = "Europe/Madrid";
}
