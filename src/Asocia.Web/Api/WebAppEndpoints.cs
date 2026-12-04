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
        // React es la unica interfaz: GET / redirige a /app/. Las rutas
        // antiguas de Razor (/Members, /Fees...) ya no existen y dan 404.
        endpoints.MapGet("/", () => Results.Redirect("/app/")).AllowAnonymous();

        endpoints.MapGet("/app", ServeIndex).AllowAnonymous();
        endpoints.MapGet("/app/{**path}", ServeIndex).AllowAnonymous();
        return endpoints;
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
