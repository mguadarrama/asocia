namespace Asocia.Web.Modules;

public static class MembersModule
{
    public static IServiceCollection AddMembers(this IServiceCollection services) => services;

    public static IEndpointRouteBuilder MapMembers(this IEndpointRouteBuilder endpoints) => endpoints;
}
