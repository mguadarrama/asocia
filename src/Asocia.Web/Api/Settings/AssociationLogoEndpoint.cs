using Asocia.Core.Settings;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Api.Settings;

// Servir el logo de la asociacion con cache. Es el mismo resultado para la
// cabecera de las paginas Razor (/settings/logo) y para React
// (/api/v1/settings/logo): tipo de contenido por extension, ETag, 304 y
// aislamiento del SVG. La pagina y la API lo comparten para no tener dos
// copias de las cabeceras de seguridad.
public static class AssociationLogoEndpoint
{
    public static async Task<IResult> GetAsync(
        IAssociationSettingsProvider provider,
        IOptions<AsociaOptions> options,
        HttpContext http,
        CancellationToken ct)
    {
        var settings = await provider.GetAsync(ct);
        if (string.IsNullOrEmpty(settings.LogoFileName)
            || settings.LogoFileName != Path.GetFileName(settings.LogoFileName))
        {
            return Results.NotFound();
        }

        var path = Path.Combine(options.Value.DataPath, "uploads", settings.LogoFileName);
        if (!File.Exists(path))
        {
            return Results.NotFound();
        }

        var contentType = Path.GetExtension(settings.LogoFileName).ToLowerInvariant() switch
        {
            ".png" => AssociationLogo.PngContentType,
            ".jpg" or ".jpeg" => AssociationLogo.JpegContentType,
            ".svg" => AssociationLogo.SvgContentType,
            _ => "application/octet-stream",
        };

        var etag = $"\"{settings.LogoFileName}\"";
        if (string.Equals(http.Request.Headers.IfNoneMatch, etag, StringComparison.Ordinal))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        http.Response.Headers.CacheControl = "public,max-age=86400";
        http.Response.Headers.ETag = etag;
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (string.Equals(contentType, AssociationLogo.SvgContentType, StringComparison.Ordinal))
        {
            // Un SVG se sirve aislado para evitar XSS a traves de la imagen.
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        }

        var bytes = await File.ReadAllBytesAsync(path, ct);
        return Results.File(bytes, contentType);
    }
}
