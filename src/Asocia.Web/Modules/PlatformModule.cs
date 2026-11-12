using System.Globalization;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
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
        services.AddRazorPages();

        return services;
    }

    public static async Task UsePlatformAsync(this WebApplication app)
    {
        app.UseRequestLocalization();
        app.UseStaticFiles();
        app.UseRouting();
        app.MapRazorPages();

        using var scope = app.Services.CreateScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        await initializer.InitializeAsync(db);
    }
}
