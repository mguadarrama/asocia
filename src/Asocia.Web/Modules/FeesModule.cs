using Asocia.Core.Fees;
using Asocia.Infrastructure.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Resources.Fees;

namespace Asocia.Web.Modules;

public static class FeesModule
{
    public static IServiceCollection AddFees(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IFeePeriodCalculator, FeePeriodCalculator>();
        services.AddScoped<IFeeChargeService, FeeChargeService>();
        services.AddScoped<IRecurringFeeService, RecurringFeeService>();
        services.AddHostedService<RecurringFeeHostedService>();
        services.AddSingleton(new NavigationItem("/Fees", typeof(FeesText), "Nav_Fees", Policies.Treasury, Order: 20));
        return services;
    }

    public static IEndpointRouteBuilder MapFees(this IEndpointRouteBuilder endpoints) => endpoints;
}
