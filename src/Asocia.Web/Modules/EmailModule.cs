using Asocia.Core.Email;
using Asocia.Infrastructure.Email;
using Asocia.Web.Api;
using Asocia.Web.Api.Email;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Asocia.Web.Resources.Email;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Asocia.Web.Modules;

public static class EmailModule
{
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));

        // Sustituye al stub LoggingEmailQueue de PlatformModule: la cola
        // real usa AsociaDbContext, asi que va como scoped.
        services.Replace(ServiceDescriptor.Scoped<IEmailQueue, EfEmailQueue>());
        services.AddScoped<IEmailTransport, SmtpEmailTransport>();
        services.AddScoped<OutboxProcessor>();
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddTransient<IEmailComposer, EmailComposer>();
        services.AddSingleton<OutboxSignal>();
        services.AddHostedService<OutboxDispatcher>();

        services.AddSingleton(new NavigationItem(
            "/Email/Outbox", typeof(EmailText), "Menu_Emails", Policies.Admin, 430,
            NavigationGroup.Settings, NavigationSection.Association));

        return services;
    }

    public static IEndpointRouteBuilder MapEmail(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapEmailOutboxApi();
        return endpoints;
    }
}
