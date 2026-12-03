using System.Globalization;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Modules;

// Cableado comun de la aplicacion: opciones, base de datos, Data Protection,
// localizacion y paginas. Cada modulo de negocio se registra aparte con su AddXxx.
public static class PlatformModule
{
    public static IServiceCollection AddPlatform(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AsociaOptions>().Bind(configuration.GetSection(AsociaOptions.SectionName));

        services.AddDbContext<AsociaDbContext>((sp, options) =>
        {
            var dataPath = sp.GetRequiredService<IOptions<AsociaOptions>>().Value.DataPath;
            options.UseSqlite($"Data Source={Path.Combine(dataPath, "app.db")}");
        });

        services.AddDataProtection();
        services.AddOptions<KeyManagementOptions>().Configure<IOptions<AsociaOptions>, ILoggerFactory>(
            (keys, app, loggers) =>
            {
                var keysDir = Path.Combine(app.Value.DataPath, "keys");
                Directory.CreateDirectory(keysDir);
                keys.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(keysDir), loggers);
            });

        services.AddLocalization();
        services.AddOptions<RequestLocalizationOptions>()
            .Configure<IOptions<AsociaOptions>, IAssociationSettingsProvider>((localization, app, settings) =>
            {
                var cultures = new[] { new CultureInfo("es"), new CultureInfo("ca") };
                localization.DefaultRequestCulture = new RequestCulture(app.Value.DefaultCulture);
                localization.SupportedCultures = cultures;
                localization.SupportedUICultures = cultures;

                // Orden: query, cookie y cultura por defecto de la asociacion.
                // Sin Accept-Language: la cabecera del navegador no puede
                // imponerse a la lengua elegida por la asociacion.
                localization.RequestCultureProviders = new List<IRequestCultureProvider>
                {
                    new QueryStringRequestCultureProvider(),
                    new CookieRequestCultureProvider(),
                    new AssociationSettingsCultureProvider(settings),
                };
            });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<LocalTime>();
        services.AddScoped<DatabaseInitializer>();

        // Sondeo de Docker y del proxy: /health solo responde Healthy o
        // Unhealthy, sin datos, y falla si SQLite no puede leer la base.
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentMember, HttpCurrentMember>();

        // Detras de Caddy, la app solo ve la IP del proxy: sin cabeceras
        // reenviadas, el limite de peticiones por IP seria una cuota global
        // para toda la asociacion. Se confia en cualquier proxy, asi que el
        // puerto de la app no puede estar expuesto a internet (solo Caddy,
        // en la red interna de Docker).
        if (configuration.GetValue<bool>("Asocia:BehindProxy", false))
        {
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });
        }

        // Stubs de la tarea 001. Las tareas 010 y 011 los sustituyen
        // por la version real registrandola en su propio AddXxx.
        services.AddSingleton<IAssociationSettingsProvider, DefaultAssociationSettingsProvider>();
        services.AddSingleton<IEmailQueue, LoggingEmailQueue>();

        services.AddAuthentication(AuthSchemes.Cookie)
            .AddCookie(AuthSchemes.Cookie, options =>
            {
                options.LoginPath = AuthSchemes.LoginPath;
                options.ReturnUrlParameter = AuthSchemes.ReturnUrlParameter;
                options.SlidingExpiration = true;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
            });

        // Con Configure<IConfiguration> en lugar de leer configuration aqui:
        // la lectura es perezosa y los tests pueden cambiarlo con UseSetting.
        services.AddOptions<CookieAuthenticationOptions>(AuthSchemes.Cookie)
            .Configure<IConfiguration>((options, configuration) =>
                options.ExpireTimeSpan = TimeSpan.FromDays(configuration.GetValue<int>("Auth:SessionDays", 30)));

        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.Member, policy => policy.RequireAuthenticatedUser());
            options.AddPolicy(
                Policies.Treasury,
                policy => policy.RequireRole(nameof(AppRole.Treasurer), nameof(AppRole.President), nameof(AppRole.Admin)));
            options.AddPolicy(
                Policies.Secretary,
                policy => policy.RequireRole(nameof(AppRole.Secretary), nameof(AppRole.President), nameof(AppRole.Admin)));
            options.AddPolicy(
                Policies.Board,
                policy => policy.RequireRole(
                    nameof(AppRole.Treasurer),
                    nameof(AppRole.Secretary),
                    nameof(AppRole.President),
                    nameof(AppRole.Admin)));
            options.AddPolicy(Policies.Admin, policy => policy.RequireRole(nameof(AppRole.Admin)));
        });

        services.AddRazorPages(options =>
        {
            options.Conventions.AuthorizeFolder("/", Policies.Member);
            options.Conventions.AllowAnonymousToPage("/Index");
            options.Conventions.AllowAnonymousToPage("/SetCulture");
            options.Conventions.AllowAnonymousToPage("/Error");
            options.Conventions.AllowAnonymousToFolder("/Auth");
        })
        .AddViewLocalization()
        .AddDataAnnotationsLocalization(options =>
            options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(ValidationText)))
        .AddMvcOptions(options =>
            options.ModelBinderProviders.Insert(0, new DateOnlyModelBinderProvider()));

        // Mensajes de model binding traducidos (es/ca): el localizador se
        // resuelve por petición, así que la cultura vigente se aplica al
        // formatear. Cubre valor no válido, valor que falta y numéricos.
        services.AddOptions<MvcOptions>().Configure<IStringLocalizerFactory>((mvc, factory) =>
        {
            var text = factory.Create(typeof(ValidationText));
            mvc.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor(
                (value, field) => string.Format(text["ModelBinding_AttemptedValueIsInvalid"], value, field));
            mvc.ModelBindingMessageProvider.SetMissingBindRequiredValueAccessor(
                field => string.Format(text["ModelBinding_MissingBindRequiredValue"], field));
            mvc.ModelBindingMessageProvider.SetMissingKeyOrValueAccessor(
                () => text["ModelBinding_MissingKeyOrValue"].Value);
            mvc.ModelBindingMessageProvider.SetMissingRequestBodyRequiredValueAccessor(
                () => text["ModelBinding_MissingRequestBodyRequiredValue"]);
            mvc.ModelBindingMessageProvider.SetNonPropertyAttemptedValueIsInvalidAccessor(
                value => string.Format(text["ModelBinding_NonPropertyAttemptedValueIsInvalid"], value));
            mvc.ModelBindingMessageProvider.SetNonPropertyUnknownValueIsInvalidAccessor(
                () => text["ModelBinding_NonPropertyUnknownValueIsInvalid"]);
            mvc.ModelBindingMessageProvider.SetUnknownValueIsInvalidAccessor(
                field => string.Format(text["ModelBinding_UnknownValueIsInvalid"], field));
            mvc.ModelBindingMessageProvider.SetValueIsInvalidAccessor(
                value => string.Format(text["ModelBinding_ValueIsInvalid"], value));
            mvc.ModelBindingMessageProvider.SetValueMustBeANumberAccessor(
                field => string.Format(text["ModelBinding_ValueMustBeANumber"], field));
            mvc.ModelBindingMessageProvider.SetValueMustNotBeNullAccessor(
                field => string.Format(text["ModelBinding_ValueMustNotBeNull"], field));
        });

        return services;
    }

    public static async Task UsePlatformAsync(this WebApplication app)
    {
        // Primera: tiene que ver la peticion original antes que nadie.
        if (app.Configuration.GetValue<bool>("Asocia:BehindProxy", false))
        {
            app.UseForwardedHeaders();
        }

        app.UseRequestLocalization();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapRazorPages();

        // Anonimo y sin datos: Docker y Caddy solo necesitan saber si la
        // app y su base de datos responden.
        app.MapHealthChecks("/health").AllowAnonymous();

        using var scope = app.Services.CreateScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        await initializer.InitializeAsync(db);
    }
}

// Abre la base de datos y ejecuta una consulta minima. Detecta tanto un
// fichero ilegible o corrupto como un volumen /data mal montado. Si algo
// falla, el servicio de health checks convierte la excepcion en Unhealthy.
internal sealed class DatabaseHealthCheck(AsociaDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT 1;";
        var value = await command.ExecuteScalarAsync(cancellationToken);

        return Convert.ToInt64(value, CultureInfo.InvariantCulture) == 1
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}
