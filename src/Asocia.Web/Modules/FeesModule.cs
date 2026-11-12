namespace Asocia.Web.Modules;

public static class FeesModule
{
    public static IServiceCollection AddFees(this IServiceCollection services) => services;

    public static IEndpointRouteBuilder MapFees(this IEndpointRouteBuilder endpoints) => endpoints;
}
