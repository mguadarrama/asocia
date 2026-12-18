using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Web.Api;
using Asocia.Web.Api.Members;
using Asocia.Web.Auth;
using Asocia.Web.Members;
using Microsoft.Extensions.Caching.Memory;

namespace Asocia.Web.Modules;

public static class MembersModule
{
    public static IServiceCollection AddMembers(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();

        // Adaptadores de salida (EF, opciones y emails) y lecturas.
        services.AddScoped<IMemberRepository, EfMemberRepository>();
        services.AddScoped<ICapitalContributionRepository, EfCapitalContributionRepository>();
        services.AddScoped<IMemberPersonalDataEraser, EfMemberPersonalDataEraser>();
        services.AddScoped<IMemberInvitationLink, AuthOptionsMemberInvitationLink>();
        services.AddScoped<IMemberInvitationEmail, MemberInvitationEmail>();
        services.AddScoped<IMemberEmailChangeNotifier, MemberEmailChangeNotifier>();
        services.AddScoped<IMemberDirectoryService, MemberDirectoryService>();
        services.AddScoped<IMemberDataExportService, MemberDataExportService>();
        services.AddScoped<ICapitalContributionQueryService, CapitalContributionQueryService>();

        // Puerto mínimo de Fees que usan la baja, el reingreso y el alta
        // (tarea 272). Lo registra Members porque solo lo usa Members; la
        // tarea 273 lo puede llevar a FeesModule.
        services.AddScoped<IMemberFeeMaintenance, EfMemberFeeMaintenance>();

        // Casos de uso de Core.
        services.AddScoped<SystemAccountManager>();
        services.AddScoped<IMemberRegistryService, MemberRegistryService>();
        services.AddScoped<IMemberEnrollmentService, MemberEnrollmentService>();
        services.AddScoped<IMemberInvitationService, MemberInvitationService>();
        services.AddScoped<IMemberAnonymizer, MemberAnonymizationService>();
        services.AddScoped<ICapitalContributionService, CapitalContributionService>();
        services.AddApiExceptionTranslator<MembersExceptionTranslator>();
        return services;
    }

    public static IEndpointRouteBuilder MapMembers(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapMembersApi();
        return endpoints;
    }
}
