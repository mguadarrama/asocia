using System.Globalization;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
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
        services.AddOptions<RequestLocalizationOptions>().Configure<IOptions<AsociaOptions>>((localization, app) =>
        {
            var cultures = new[] { new CultureInfo("es"), new CultureInfo("ca") };
            localization.DefaultRequestCulture = new RequestCulture(app.Value.DefaultCulture);
            localization.SupportedCultures = cultures;
            localization.SupportedUICultures = cultures;
        });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<DatabaseInitializer>();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentMember, HttpCurrentMember>();

        // Stubs de la tarea 001. Las tareas 010 y 011 los sustituyen
        // por la version real registrandola en su propio AddXxx.
        services.AddSingleton<IAssociationSettingsProvider, DefaultAssociationSettingsProvider>();
        services.AddSingleton<IEmailQueue, LoggingEmailQueue>();

        var sessionDays = configuration.GetValue<int?>("Auth:SessionDays") ?? 30;
        services.AddAuthentication(AuthSchemes.Cookie)
            .AddCookie(AuthSchemes.Cookie, options =>
            {
                options.LoginPath = AuthSchemes.LoginPath;
                options.ExpireTimeSpan = TimeSpan.FromDays(sessionDays);
                options.SlidingExpiration = true;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
            });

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
        });

        // La cultura por defecto de la asociacion es el ultimo recurso,
        // detras de la query, la cookie y la cabecera del navegador.
        services.AddOptions<RequestLocalizationOptions>()
            .Configure<IAssociationSettingsProvider>((localization, provider) =>
                localization.RequestCultureProviders?.Add(new AssociationSettingsCultureProvider(provider)));

        return services;
    }

    public static async Task UsePlatformAsync(this WebApplication app)
    {
        app.UseRequestLocalization();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapRazorPages();

        using var scope = app.Services.CreateScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        await initializer.InitializeAsync(db);
    }
}
