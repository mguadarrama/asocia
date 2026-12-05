using Asocia.Core.Ledger;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Api;
using Asocia.Web.Api.Documents;
using Asocia.Web.Api.Ledger;
using Asocia.Web.Auth;

namespace Asocia.Web.Modules;

public static class LedgerModule
{
    public static IServiceCollection AddLedger(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SupportingDocumentOptions>(
            configuration.GetSection("Asocia:SupportingDocuments"));
        services.AddScoped<ICategorizationService, CategorizationService>();
        services.AddScoped<ICashBookService, CashBookService>();
        services.AddScoped<ICashBookQueryService, CashBookQueryService>();
        services.AddScoped<ICashAccountService, CashAccountService>();
        services.AddScoped<ILedgerCategoryService, LedgerCategoryService>();
        services.AddScoped<ILedgerMovementQueryService, LedgerMovementQueryService>();
        services.AddScoped<IAccountStatementReport, AccountStatementReportService>();
        services.AddScoped<ILedgerExportService, LedgerExportService>();
        services.AddScoped<ISupportingDocumentService, SupportingDocumentService>();

        services.AddApiExceptionTranslator<LedgerExceptionTranslator>();
        services.AddApiExceptionTranslator<SupportingDocumentExceptionTranslator>();

        return services;
    }

    public static IEndpointRouteBuilder MapLedger(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapLedgerApi();
        endpoints.ApiV1().MapSupportingDocumentsApi();
        return endpoints;
    }
}
