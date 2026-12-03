using Asocia.Core.Ledger;
using Asocia.Infrastructure.Ledger;
using Asocia.Web.Api;
using Asocia.Web.Api.Ledger;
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
        services.AddScoped<ICashBookQueryService, CashBookQueryService>();
        services.AddScoped<ICashAccountService, CashAccountService>();
        services.AddScoped<ILedgerCategoryService, LedgerCategoryService>();
        services.AddScoped<ILedgerMovementQueryService, LedgerMovementQueryService>();
        services.AddScoped<IAccountStatementReport, AccountStatementReportService>();

        services.AddApiExceptionTranslator<LedgerExceptionTranslator>();

        services.AddScoped<PendingClassificationBadge>();

        services.AddSingleton(new NavigationItem(
            "/Ledger/Classify", typeof(LedgerText), "Link_Classify", Policies.Treasury, 120,
            NavigationGroup.Treasury, BadgeType: typeof(PendingClassificationBadge)));
        services.AddSingleton(new NavigationItem(
            "/Ledger/Cash", typeof(LedgerText), "Link_Cash", Policies.Treasury, 130,
            NavigationGroup.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Ledger/Statement", typeof(LedgerText), "Link_Statement", Policies.Board, 230,
            NavigationGroup.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Ledger/Categories", typeof(LedgerText), "Categories_Title", Policies.Treasury, 320,
            NavigationGroup.Settings, NavigationSection.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Ledger/Rules", typeof(LedgerText), "Rules_Title", Policies.Treasury, 330,
            NavigationGroup.Settings, NavigationSection.Treasury));
        services.AddSingleton(new NavigationItem(
            "/Ledger/CashAccounts", typeof(LedgerText), "Nav_CashAccounts", Policies.Treasury, 350,
            NavigationGroup.Settings, NavigationSection.Treasury));

        return services;
    }

    public static IEndpointRouteBuilder MapLedger(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapLedgerApi();
        return endpoints;
    }
}
