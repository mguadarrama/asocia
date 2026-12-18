using Asocia.Core.Members;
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
        services.AddScoped<IMemberRegistryService, MemberRegistryService>();
        services.AddScoped<IMemberDirectoryService, MemberDirectoryService>();
        services.AddScoped<IMemberDataExportService, MemberDataExportService>();
        services.AddScoped<IMemberEnrollmentService, MemberEnrollmentService>();
        services.AddScoped<IMemberInvitationService, MemberInvitationService>();
        services.AddScoped<IMemberInvitationEmail, MemberInvitationEmail>();
        services.AddScoped<IMemberEmailChangeNotifier, MemberEmailChangeNotifier>();
        services.AddScoped<IMemberAnonymizer, MemberAnonymizer>();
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
