using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Api;
using Asocia.Web.Api.Public;
using Asocia.Web.Api.Settings;
using Asocia.Web.Auth;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Asocia.Web.Modules;

public static class SettingsModule
{
    public static IServiceCollection AddSettings(this IServiceCollection services, IConfiguration configuration)
    {
        // Sustituye al stub de la tarea 001. Replace en lugar de Add para
        // que solo quede un IAssociationSettingsProvider, en singleton.
        services.Replace(ServiceDescriptor.Singleton<IAssociationSettingsProvider, DbAssociationSettingsProvider>());

        // Adaptadores de salida (EF y ficheros) y lecturas.
        services.AddScoped<IAssociationSettingsRepository, EfAssociationSettingsRepository>();
        services.AddScoped<IMemberRoleRepository, EfMemberRoleRepository>();
        services.AddScoped<IAssociationClock, SettingsAssociationClock>();
        services.AddScoped<IAssociationLogoStorage, FileAssociationLogoStorage>();
        services.AddScoped<IRoleAssignmentQueryService, RoleAssignmentQueryService>();
        services.AddScoped<IPrivacySettingsQueryService, PrivacySettingsQueryService>();

        // Casos de uso de Core.
        services.AddScoped<IRoleAssignmentService, RoleAssignmentService>();
        services.AddScoped<IAssociationSettingsService, AssociationSettingsService>();
        services.AddScoped<IPrivacySettingsService, PrivacySettingsService>();
        services.AddScoped<ISystemAccountManagementService, SystemAccountManagementService>();

        services.AddApiExceptionTranslator<SettingsExceptionTranslator>();

        // Limite por IP del boton que muestra el contacto de la portada.
        // Es una politica aparte: no toca la del enlace magico (AuthModule)
        // y su 429 lleva un codigo propio, no "auth.rate_limited".
        services.AddRateLimiter(options =>
            options.AddPolicy<string, PublicContactRateLimitPolicy>(
                PublicContactRateLimitPolicy.Name));

        return services;
    }

    public static IEndpointRouteBuilder MapSettings(this IEndpointRouteBuilder endpoints)
    {
        // El logo va en /settings/logo con caché. Es anónimo porque la
        // cabecera lo muestra también en las páginas públicas. La misma
        // respuesta la sirve /api/v1/settings/logo para React.
        endpoints.MapGet("/settings/logo", AssociationLogoEndpoint.GetAsync)
            .AllowAnonymous();

        // ApiModule conserva /settings/public (tarea 200) para no tocar la
        // base común; el resto de la API del módulo se registra aquí.
        endpoints.ApiV1().MapSettingsAdminApi();

        // Portada publica: anonima, sin datos internos y con su propio grupo
        // (el POST que revela el contacto no lleva antiforgery).
        endpoints.MapPublicHomeApi();

        return endpoints;
    }
}
