using Microsoft.Extensions.Logging;

namespace Asocia.Web.Api;

// Analitica opcional de la portada publica. Las dos propiedades tienen que
// estar configuradas y ser validas; en cualquier otro caso no se inyecta nada.
public sealed class AnalyticsOptions
{
    public const string SectionName = "Asocia:Analytics";

    public string? UmamiScriptUrl { get; set; }
    public string? UmamiWebsiteId { get; set; }

    public bool IsEnabled =>
        !string.IsNullOrEmpty(UmamiScriptUrl) && !string.IsNullOrEmpty(UmamiWebsiteId);

    internal void ValidateAndNormalize(ILogger<AnalyticsOptions> logger)
    {
        UmamiScriptUrl = UmamiScriptUrl?.Trim();
        UmamiWebsiteId = UmamiWebsiteId?.Trim();
        if (string.IsNullOrEmpty(UmamiScriptUrl) || string.IsNullOrEmpty(UmamiWebsiteId))
        {
            Disable();
            return;
        }

        var validUrl = Uri.TryCreate(UmamiScriptUrl, UriKind.Absolute, out var scriptUri)
            && (string.Equals(scriptUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || (string.Equals(scriptUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(scriptUri.Host, "localhost", StringComparison.OrdinalIgnoreCase)));
        var validWebsiteId = Guid.TryParse(UmamiWebsiteId, out _);
        if (validUrl && validWebsiteId)
        {
            return;
        }

        Disable();
        logger.LogWarning(
            "La analitica de Umami se ha desactivado: la URL del script tiene que ser absoluta y HTTPS " +
            "(HTTP solo en localhost), y el identificador del sitio tiene que ser un GUID.");
    }

    private void Disable()
    {
        UmamiScriptUrl = null;
        UmamiWebsiteId = null;
    }
}
