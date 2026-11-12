namespace Asocia.Web.Modules;

public static class MembersModule
{
    public static IServiceCollection AddMembers(this IServiceCollection services, IConfiguration configuration) => services;

    public static IEndpointRouteBuilder MapMembers(this IEndpointRouteBuilder endpoints) => endpoints;
}
