namespace Asocia.Core.Auth;

// Opciones de la seccion "Auth" de la configuracion.
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    // Minutos de validez de cada enlace magico.
    public int MagicLinkMinutes { get; set; } = 15;

    // Dias de duracion de la cookie de sesion (deslizante).
    public int SessionDays { get; set; } = 30;

    // URL publica para construir los enlaces. Nunca se usa la cabecera
    // Host de la peticion, porque se puede falsificar.
    public string? PublicBaseUrl { get; set; }

    // Email del administrador inicial (ver BootstrapAdminInitializer).
    public string? BootstrapAdminEmail { get; set; }
}
