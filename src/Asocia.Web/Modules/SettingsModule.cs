namespace Asocia.Web.Modules;

public static class SettingsModule
{
    public static IServiceCollection AddSettings(this IServiceCollection services) => services;

    public static IEndpointRouteBuilder MapSettings(this IEndpointRouteBuilder endpoints) => endpoints;
}
