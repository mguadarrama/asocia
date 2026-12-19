using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Web.Api;
using Asocia.Web.Api.Banking;
using Asocia.Web.Auth;

namespace Asocia.Web.Modules;

public static class BankingModule
{
    public static IServiceCollection AddBanking(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IBankStatementParser, CaixaBankXlsParser>();
        services.AddSingleton<IBankStatementParser, CaixaEnginyersHtmlParser>();
        services.AddScoped<IBankImportRepository, EfBankImportRepository>();
        services.AddScoped<IBankAccountRepository, EfBankAccountRepository>();
        services.AddScoped<IBankMovementRepository, EfBankMovementRepository>();
        services.AddScoped<IBankStatementImportQueryService, BankStatementImportQueryService>();
        services.AddScoped<IBankStatementImporter, BankStatementImporter>();
        services.AddScoped<IBankAccountQueryService, BankAccountQueryService>();
        services.AddScoped<IBankAccountService, BankAccountService>();
        services.AddScoped<IBankMovementService, BankMovementService>();
        services.AddSingleton(new MatchingWeights());
        services.AddSingleton<IPaymentMatcher, PaymentMatcher>();
        services.AddScoped<IPayerAliasRepository, EfPayerAliasRepository>();
        services.AddScoped<IPaymentCandidateQueryService, PaymentCandidateQueryService>();
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddScoped<IReconciliationReviewQueryService, ReconciliationReviewQueryService>();
        services.AddScoped<IReconciliationReviewService, ReconciliationReviewService>();

        services.AddApiExceptionTranslator<BankingExceptionTranslator>();

        return services;
    }

    public static IEndpointRouteBuilder MapBanking(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapBankingApi();
        return endpoints;
    }
}
