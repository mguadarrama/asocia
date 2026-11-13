using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Resources.Banking;

namespace Asocia.Web.Modules;

public static class BankingModule
{
    public static IServiceCollection AddBanking(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IBankStatementParser, CaixaBankXlsParser>();
        services.AddScoped<IBankStatementImporter, BankStatementImporter>();
        services.AddSingleton(new MatchingWeights());
        services.AddSingleton<IPaymentMatcher, PaymentMatcher>();
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddSingleton(new NavigationItem("/Banking", typeof(BankingText), "Nav_Banking", Policies.Treasury, Order: 30));
        return services;
    }

    public static IEndpointRouteBuilder MapBanking(this IEndpointRouteBuilder endpoints) => endpoints;
}
