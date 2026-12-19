using Asocia.Core.Email;
using Asocia.Infrastructure.Email;
using Asocia.Web.Api;
using Asocia.Web.Api.Email;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Asocia.Web.Modules;

public static class EmailModule
{
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));

        // Sustituye al stub LoggingEmailQueue de PlatformModule: la cola
        // real (Core) guarda en la base de datos, asi que va como scoped.
        services.Replace(ServiceDescriptor.Scoped<IEmailQueue, OutboxEmailQueue>());
        services.AddScoped<OutboxProcessor>();
        services.AddScoped<IOutboxService, OutboxService>();

        // Adaptadores de salida de la cola.
        services.AddScoped<IEmailOutboxRepository, EfEmailOutboxRepository>();
        services.AddScoped<IOutboxQueryService, OutboxQueryService>();
        services.AddScoped<IEmailTransport, SmtpEmailTransport>();
        services.AddSingleton<IEmailOutboxSettings, OptionsEmailOutboxSettings>();
        services.AddSingleton<IEmailBodyProtector, DataProtectionEmailBodyProtector>();
        services.AddSingleton<IEmailSendErrorClassifier, OutboxErrorClassifier>();
        services.AddSingleton<IEmailOutboxMonitor, LoggingEmailOutboxMonitor>();
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<IOutboxNotifier>(sp => sp.GetRequiredService<OutboxSignal>());
        services.AddTransient<IEmailComposer, EmailComposer>();
        services.AddHostedService<OutboxDispatcher>();

        return services;
    }

    public static IEndpointRouteBuilder MapEmail(this IEndpointRouteBuilder endpoints)
    {
        endpoints.ApiV1().MapEmailOutboxApi();
        return endpoints;
    }
}
