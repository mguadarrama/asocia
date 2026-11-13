using Asocia.Core.Ledger;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Resources.Ledger;

namespace Asocia.Web.Modules;

public static class LedgerModule
{
    public static IServiceCollection AddLedger(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ICategorizationService, CategorizationService>();
        services.AddScoped<ICashBookService, CashBookService>();
        services.AddScoped<IAccountStatementReport, AccountStatementReportService>();
        services.AddSingleton(new NavigationItem("/Ledger/Classify", typeof(LedgerText), "Nav_Ledger", Policies.Treasury, Order: 40));
        return services;
    }

    public static IEndpointRouteBuilder MapLedger(this IEndpointRouteBuilder endpoints) => endpoints;
}
