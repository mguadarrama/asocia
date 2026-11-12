namespace Asocia.Web.Configuration;

// Opciones de la seccion "Asocia" de la configuracion.
// La tarea 010 las movera a la base de datos cuando toque.
public sealed class AsociaOptions
{
    public const string SectionName = "Asocia";
    public static readonly AsociaOptions Defaults = new();

    public string DataPath { get; set; } = "/data";
    public string DefaultCulture { get; set; } = "es";
}
