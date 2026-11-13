using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;

namespace Asocia.Web.Modules;

public static class BankingModule
{
    public static IServiceCollection AddBanking(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IBankStatementParser, CaixaBankXlsParser>();
        return services;
    }

    public static IEndpointRouteBuilder MapBanking(this IEndpointRouteBuilder endpoints) => endpoints;
}
