namespace Asocia.Web.Modules;

public static class AuthModule
{
    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration configuration) => services;

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder endpoints) => endpoints;
}
