using System.Threading.RateLimiting;
using Asocia.Core.Auth;
using Asocia.Infrastructure.Auth;
using Asocia.Web.Api;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;

namespace Asocia.Web.Modules;

public static class AuthModule
{
    // Politica del rate limiter para pedir enlaces: 10 peticiones por IP
    // cada 15 minutos. El limite por email (3 por email cada 15 minutos,
    // contado en la base de datos) lo aplica MagicLinkService.
    public const string MagicLinkPolicy = "magic-link";

    // Nombre del entorno de tests, para emitir la cookie sin Secure
    // (igual que en desarrollo).
    private const string TestingEnvironment = "Testing";

    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));

        services.AddScoped<IMagicLinkService, MagicLinkService>();
        services.AddScoped<IMemberSignInService, MemberSignInService>();
        services.AddScoped<AuthSessionValidator>();
        services.AddSingleton<LoginRequestQueue>();
        services.AddHostedService<BootstrapAdminInitializer>();
        services.AddHostedService<ExpiredTokenCleanupService>();
        services.AddHostedService<LoginRequestConsumer>();

        // La cookie Asocia.Auth se declara en PlatformModule (no se toca):
        // aqui solo se anade lo que necesita este modulo. En produccion
        // Caddy termina el HTTPS y la app recibe HTTP: la cookie siempre
        // lleva Secure. Solo en desarrollo y en tests (HTTP directo) se
        // emite segun el esquema de la peticion.
        services
            .AddOptions<CookieAuthenticationOptions>(AuthSchemes.Cookie)
            .PostConfigure<IHostEnvironment>((options, env) =>
            {
                options.Cookie.SecurePolicy =
                    env.IsDevelopment() || env.IsEnvironment(TestingEnvironment)
                        ? CookieSecurePolicy.SameAsRequest
                        : CookieSecurePolicy.Always;
                options.Events ??= new CookieAuthenticationEvents();
                options.Events.OnValidatePrincipal = context =>
                {
                    var validator = context.HttpContext.RequestServices.GetRequiredService<AuthSessionValidator>();
                    return validator.ValidateAsync(context);
                };
            });

        services.AddRateLimiter(options =>
        {
            options.AddPolicy(
                MagicLinkPolicy,
                context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(15),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    }));
            options.OnRejected = async (context, _) =>
            {
                // En /api nunca se redirige: React necesita un error con
                // codigo para poder mostrarlo.
                if (context.HttpContext.Request.Path.StartsWithSegments("/api"))
                {
                    await ApiProblems.WriteAsync(
                        context.HttpContext,
                        StatusCodes.Status429TooManyRequests,
                        ApiErrorCodes.AuthRateLimited);
                    return;
                }

                // La pagina de login siempre muestra el mismo mensaje
                // generico: redirige alli en lugar de devolver un error.
                if (context.HttpContext.Request.Query.ContainsKey("sent"))
                {
                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                }
                else
                {
                    context.HttpContext.Response.Redirect(AuthSchemes.LoginPath);
                }
            };
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        });

        return services;
    }

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder endpoints)
    {
        // UseRateLimiter tiene que estar en el pipeline para que la
        // politica [EnableRateLimiting] de la pagina de login se aplique.
        if (endpoints is WebApplication app)
        {
            app.UseRateLimiter();
        }

        return endpoints;
    }
}
