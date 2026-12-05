using Asocia.Core.Settings;

namespace Asocia.Web.Api;

// Aloja la app de React compilada en wwwroot/app. Los ficheros existentes
// los sirve el middleware de estaticos (configurado en ApiModule); todo lo
// demas que empiece por /app devuelve index.html para que React Router
// resuelva la ruta. Si no hay index.html (tests, despliegue incompleto),
// 404 en vez de una pagina vacia.
public static class WebAppEndpoints
{
    private const string IndexFileName = "index.html";

    public static IEndpointRouteBuilder MapWebApp(this IEndpointRouteBuilder endpoints)
    {
        // La portada publica vive en "/". Apagada desde Ajustes, "/" vuelve
        // a llevar a la intranet como antes de la tarea 254.
        endpoints.MapGet("/", ServeHome).AllowAnonymous();

        endpoints.MapGet("/app", ServeIndex).AllowAnonymous();
        endpoints.MapGet("/app/{**path}", ServeIndex).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> ServeHome(
        IAssociationSettingsProvider settings,
        HttpContext http,
        IWebHostEnvironment environment,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        if (!association.PublicHomeEnabled)
        {
            return Results.Redirect("/app/");
        }

        // Mismo index.html (no-cache) que /app: la app de React distingue la
        // portada por la ruta del navegador.
        return ServeIndex(http, environment);
    }

    internal static IResult ServeIndex(HttpContext http, IWebHostEnvironment environment)
    {
        var webRoot = environment.WebRootPath
            ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var indexPath = Path.Combine(webRoot, "app", IndexFileName);
        if (!File.Exists(indexPath))
        {
            return Results.NotFound();
        }

        // El HTML que arranca React no se cachea: tiene que apuntar a los
        // assets de la version desplegada. Los assets con hash si llevan
        // cache larga (se configura en el middleware de estaticos).
        http.Response.Headers.CacheControl = "no-cache";
        return Results.File(indexPath, "text/html; charset=utf-8");
    }
}
