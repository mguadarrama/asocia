using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Web.Api;
using Asocia.Web.Api.Banking;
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
        services.AddScoped<IBankAccountService, BankAccountService>();
        services.AddScoped<IBankMovementService, BankMovementService>();
        services.AddSingleton(new MatchingWeights());
        services.AddSingleton<IPaymentMatcher, PaymentMatcher>();
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddScoped<IReconciliationReviewService, ReconciliationReviewService>();

        services.AddApiExceptionTranslator<BankingExceptionTranslator>();

        services.AddScoped<PendingIncomeBadge>();

        services.AddSingleton(new NavigationItem(
            "/Banking/Import", typeof(BankingText), "Import_Title", Policies.Treasury, 100,
            NavigationGroup.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Banking/Reconcile", typeof(BankingText), "Reconcile_Title", Policies.Treasury, 110,
            NavigationGroup.Treasury, BadgeType: typeof(PendingIncomeBadge)));
        services.AddSingleton(new NavigationItem(
            "/Banking", typeof(BankingText), "Nav_Movements", Policies.Treasury, 200,
            NavigationGroup.Treasury, SeparatorBefore: true));
        services.AddSingleton(new NavigationItem(
            "/Banking/Accounts", typeof(BankingText), "Accounts_Title", Policies.Treasury, 340,
            NavigationGroup.Settings, NavigationSection.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Banking/Imports", typeof(BankingText), "Imports_Title", Policies.Treasury, 360,
            NavigationGroup.Settings, NavigationSection.Treasury));

        return services;
    }

    public static IEndpointRouteBuilder MapBanking(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapBankingApi();
        return endpoints;
    }
}
