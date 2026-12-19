using Asocia.Core.Ledger;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Api;
using Asocia.Web.Api.Documents;
using Asocia.Web.Api.Ledger;
using Asocia.Web.Auth;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Modules;

public static class LedgerModule
{
    public static IServiceCollection AddLedger(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SupportingDocumentOptions>(
            configuration.GetSection("Asocia:SupportingDocuments"));
        // El caso de uso de Core recibe el valor, sin IOptions.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<SupportingDocumentOptions>>().Value);

        // Buzon de justificantes: cliente IMAP, procesador y servicio en
        // segundo plano. Sin Inbox:Imap:Host el servicio no se conecta.
        services.Configure<InboxOptions>(configuration.GetSection(InboxOptions.SectionName));
        services.AddSingleton<InboxStatusStore>();
        services.AddSingleton<IInboxClient, MailKitInboxClient>();
        services.AddScoped<IInboxSenderDirectory, EfInboxSenderDirectory>();
        services.AddSingleton<IInboxSettings, InboxOptionsSettings>();
        services.AddSingleton<IInboxMonitor, InboxMonitor>();
        services.AddScoped<InboxProcessor>();
        services.AddHostedService<SupportingDocumentInboxService>();

        // Adaptadores de salida (EF) y lecturas.
        services.AddScoped<ILedgerCategoryRepository, EfLedgerCategoryRepository>();
        services.AddScoped<ILedgerCategoryQueryService, LedgerCategoryQueryService>();
        services.AddScoped<ICashAccountRepository, EfCashAccountRepository>();
        services.AddScoped<ICashAccountQueryService, CashAccountQueryService>();
        services.AddScoped<ICashMovementRepository, EfCashMovementRepository>();
        services.AddScoped<ICategoryRuleRepository, EfCategoryRuleRepository>();
        services.AddScoped<ICategoryRuleQueryService, CategoryRuleQueryService>();
        services.AddScoped<ILedgerBankTransactionRepository, EfBankMovementRepository>();
        services.AddScoped<ISupportingDocumentRepository, EfSupportingDocumentRepository>();
        services.AddScoped<ISupportingDocumentQueryService, SupportingDocumentQueryService>();
        services.AddScoped<IDocumentStorage, FileDocumentStorage>();
        services.AddScoped<ILedgerExportQueryService, LedgerExportQueryService>();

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
