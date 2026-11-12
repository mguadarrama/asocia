namespace Asocia.Web.Modules;

public static class EmailModule
{
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration) => services;

    public static IEndpointRouteBuilder MapEmail(this IEndpointRouteBuilder endpoints) => endpoints;
}
