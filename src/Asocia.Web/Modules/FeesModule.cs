using Asocia.Core.Fees;
using Asocia.Infrastructure.Fees;
using Asocia.Web.Api;
using Asocia.Web.Api.Fees;
using Asocia.Web.Auth;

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
        services.AddScoped<IReceiptService, ReceiptService>();
        services.AddScoped<IReceiptPdfGenerator, ReceiptPdfGenerator>();
        services.AddHostedService<RecurringFeeHostedService>();

        services.AddApiExceptionTranslator<FeesExceptionTranslator>();

        return services;
    }

    public static IEndpointRouteBuilder MapFees(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapFeesApi();
        return endpoints;
    }
}
