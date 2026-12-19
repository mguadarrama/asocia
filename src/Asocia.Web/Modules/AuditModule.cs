using Asocia.Core.Audit;
using Asocia.Infrastructure.Audit;
using Asocia.Web.Api;
using Asocia.Web.Api.Audit;

namespace Asocia.Web.Modules;

public static class AuditModule
{
    public static IServiceCollection AddAudit(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAuditRepository, EfAuditRepository>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        return services;
    }

    public static IEndpointRouteBuilder MapAudit(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapAuditApi();
        return endpoints;
    }
}
