using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Pages.Settings;
using Asocia.Web.Resources.Settings;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Modules;

public static class SettingsModule
{
    public static IServiceCollection AddSettings(this IServiceCollection services, IConfiguration configuration)
    {
        // Sustituye al stub de la tarea 001. Replace en lugar de Add para
        // que solo quede un IAssociationSettingsProvider, en singleton.
        services.Replace(ServiceDescriptor.Singleton<IAssociationSettingsProvider, DbAssociationSettingsProvider>());
        services.AddScoped<IRoleAssignmentService, RoleAssignmentService>();
        services.AddScoped<IAssociationSettingsService, AssociationSettingsService>();
        services.AddScoped<IPrivacySettingsService, PrivacySettingsService>();
        services.AddScoped<ISystemAccountManagementService, SystemAccountManagementService>();
        services.AddScoped<PrivacyCandidatesBadge>();

        services.AddSingleton(new NavigationItem(
            "/Settings/Association", typeof(SettingsText), "Nav_Settings", Policies.Admin, 410,
            NavigationGroup.Settings, NavigationSection.Association));
        services.AddSingleton(new NavigationItem(
            "/Settings/Privacy", typeof(SettingsText), "Nav_Privacy", Policies.Admin, 415,
            NavigationGroup.Settings, NavigationSection.Association,
            typeof(PrivacyCandidatesBadge)));
        services.AddSingleton(new NavigationItem(
            "/Settings/Roles", typeof(SettingsText), "Nav_Roles", Policies.Admin, 420,
            NavigationGroup.Settings, NavigationSection.Association));

        return services;
    }

    public static IEndpointRouteBuilder MapSettings(this IEndpointRouteBuilder endpoints)
    {
        // El logo va en /settings/logo con caché. Es anónimo porque la
        // cabecera lo muestra también en las páginas públicas.
        endpoints.MapGet("/settings/logo", async (
            IAssociationSettingsProvider provider,
            IOptions<AsociaOptions> options,
            HttpContext http,
            CancellationToken ct) =>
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
                // Un SVG se sirve aislado para evitar XSS a través de la imagen.
                http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
            }

            var bytes = await File.ReadAllBytesAsync(path, ct);
            return Results.File(bytes, contentType);
        }).AllowAnonymous();

        return endpoints;
    }
}
