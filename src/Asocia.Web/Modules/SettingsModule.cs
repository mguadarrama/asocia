using Asocia.Core.Settings;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Api;
using Asocia.Web.Api.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Pages.Settings;
using Asocia.Web.Resources.Settings;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        services.AddApiExceptionTranslator<SettingsExceptionTranslator>();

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
        // cabecera lo muestra también en las páginas públicas. La misma
        // respuesta la sirve /api/v1/settings/logo para React.
        endpoints.MapGet("/settings/logo", AssociationLogoEndpoint.GetAsync)
            .AllowAnonymous();

        // ApiModule conserva /settings/public (tarea 200) para no tocar la
        // base común; el resto de la API del módulo se registra aquí.
        endpoints.ApiV1().MapSettingsAdminApi();

        return endpoints;
    }
}
