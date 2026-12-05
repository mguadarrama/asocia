using Asocia.Core.Ledger;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Api;
using Asocia.Web.Api.Ledger;
using Asocia.Web.Auth;

namespace Asocia.Web.Modules;

public static class LedgerModule
{
    public static IServiceCollection AddLedger(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ICategorizationService, CategorizationService>();
        services.AddScoped<ICashBookService, CashBookService>();
        services.AddScoped<ICashBookQueryService, CashBookQueryService>();
        services.AddScoped<ICashAccountService, CashAccountService>();
        services.AddScoped<ILedgerCategoryService, LedgerCategoryService>();
        services.AddScoped<ILedgerMovementQueryService, LedgerMovementQueryService>();
        services.AddScoped<IAccountStatementReport, AccountStatementReportService>();
        services.AddScoped<ILedgerExportService, LedgerExportService>();

        services.AddApiExceptionTranslator<LedgerExceptionTranslator>();

        return services;
    }

    public static IEndpointRouteBuilder MapLedger(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapLedgerApi();
        return endpoints;
    }
}
