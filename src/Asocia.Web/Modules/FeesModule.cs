using Asocia.Core.Fees;
using Asocia.Infrastructure.Fees;
using Asocia.Web.Api;
using Asocia.Web.Api.Fees;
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
        services.AddScoped<IFeeChargeQueryService, FeeChargeQueryService>();
        services.AddScoped<IFeeTypeService, FeeTypeService>();
        services.AddScoped<IRecurringFeeService, RecurringFeeService>();
        services.AddHostedService<RecurringFeeHostedService>();

        services.AddApiExceptionTranslator<FeesExceptionTranslator>();

        services.AddSingleton(new NavigationItem(
            "/Fees/Charges", typeof(FeesText), "Charges_Index_Title", Policies.Treasury, 220,
            NavigationGroup.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Fees/Types", typeof(FeesText), "Types_Title", Policies.Treasury, 310,
            NavigationGroup.Settings, NavigationSection.Treasury));

        return services;
    }

    public static IEndpointRouteBuilder MapFees(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapFeesApi();
        return endpoints;
    }
}
