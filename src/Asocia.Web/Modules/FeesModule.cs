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
        // Adaptadores de salida (EF y PDF) y lecturas.
        services.AddScoped<IFeeChargeRepository, EfFeeChargeRepository>();
        services.AddScoped<IFeeTypeRepository, EfFeeTypeRepository>();
        services.AddScoped<IReceiptRepository, EfReceiptRepository>();
        services.AddScoped<IReceiptIssuerProvider, EfReceiptIssuerProvider>();
        services.AddScoped<IFeeChargeQueryService, FeeChargeQueryService>();
        services.AddScoped<IFeeTypeQueryService, FeeTypeQueryService>();
        services.AddScoped<IReceiptQueryService, ReceiptQueryService>();
        services.AddScoped<IReceiptPdfGenerator, ReceiptPdfGenerator>();
        services.AddSingleton<IFeePeriodCalculator, FeePeriodCalculator>();

        // Casos de uso de Core.
        services.AddScoped<ReceiptSynchronizer>();
        services.AddScoped<IFeeChargeService, FeeChargeService>();
        services.AddScoped<IFeeTypeService, FeeTypeService>();
        services.AddScoped<IRecurringFeeService, RecurringFeeService>();
        services.AddScoped<IReceiptService, ReceiptService>();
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
