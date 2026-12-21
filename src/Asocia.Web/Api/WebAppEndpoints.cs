using System.Text.Encodings.Web;
using Asocia.Core.Settings;
using Microsoft.Extensions.Options;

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
        IOptions<AnalyticsOptions> analyticsOptions,
        HttpContext http,
        IWebHostEnvironment environment,
        CancellationToken ct)
    {
        var association = await settings.GetAsync(ct);
        if (!association.PublicHomeEnabled)
        {
            return Results.Redirect("/app/");
        }

        var analytics = analyticsOptions.Value;
        if (!analytics.IsEnabled)
        {
            // Sin analitica se conserva exactamente el servido de siempre.
            return ServeIndex(http, environment);
        }

        // Mismo index.html (no-cache) que /app: la app de React distingue la
        // portada por la ruta del navegador. Solo esta respuesta se transforma.
        var indexPath = GetIndexPath(environment);
        if (!File.Exists(indexPath))
        {
            return Results.NotFound();
        }

        var html = await File.ReadAllTextAsync(indexPath, ct);
        var closingHead = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (closingHead >= 0)
        {
            var scripts = BuildUmamiScripts(analytics.UmamiScriptUrl!, analytics.UmamiWebsiteId!);
            html = html.Insert(closingHead, scripts);
        }

        SetHtmlCacheHeaders(http);
        return Results.Content(html, "text/html; charset=utf-8");
    }

    internal static IResult ServeIndex(HttpContext http, IWebHostEnvironment environment)
    {
        var indexPath = GetIndexPath(environment);
        if (!File.Exists(indexPath))
        {
            return Results.NotFound();
        }

        SetHtmlCacheHeaders(http);
        return Results.File(indexPath, "text/html; charset=utf-8");
    }

    // Publica para probar la codificacion sin tener que convertir valores
    // invalidos en configuracion valida. Los valores reales ya han pasado por
    // AnalyticsOptions, pero el HTML siempre codifica sus atributos.
    public static string BuildUmamiScripts(string scriptUrl, string websiteId) =>
        "<script>window.asociaUmamiBeforeSend = function (type, payload) {" +
        "try {" +
        "var path = payload.url ? new URL(payload.url, window.location.href).pathname : window.location.pathname;" +
        "if (path === '/app' || path.startsWith('/app/')) { return false; }" +
        "} catch { return false; }" +
        "return payload; };</script>\n" +
        $"<script defer src=\"{HtmlEncoder.Default.Encode(scriptUrl)}\" " +
        $"data-website-id=\"{HtmlEncoder.Default.Encode(websiteId)}\" " +
        "data-before-send=\"asociaUmamiBeforeSend\" data-do-not-track=\"true\"></script>\n";

    private static string GetIndexPath(IWebHostEnvironment environment)
    {
        var webRoot = environment.WebRootPath
            ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        return Path.Combine(webRoot, "app", IndexFileName);
    }

    private static void SetHtmlCacheHeaders(HttpContext http)
    {
        // El HTML que arranca React no se cachea: tiene que apuntar a los
        // assets de la version desplegada. Los assets con hash si llevan
        // cache larga (se configura en el middleware de estaticos).
        http.Response.Headers.CacheControl = "no-cache";
    }
}
