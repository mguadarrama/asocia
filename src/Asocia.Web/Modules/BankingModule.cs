namespace Asocia.Web.Modules;

public static class BankingModule
{
    public static IServiceCollection AddBanking(this IServiceCollection services) => services;

    public static IEndpointRouteBuilder MapBanking(this IEndpointRouteBuilder endpoints) => endpoints;
}
