using System.Collections.Concurrent;
using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Support;

// Fabrica de la app para los tests: cada test usa su propia carpeta temporal
// como DataPath, que llega a AsociaOptions via UseSetting. Ademas registra
// un FakeTimeProvider propio, un FakeEmailTransport en memoria y, salvo que
// UseRealAuthentication sea true, el esquema de autenticacion de test
// (cabecera X-Test-Member). Con autenticacion real la app usa su cookie,
// lo que permite probar redirecciones al login.
//
// Tarea 261 (acelerar los tests): cada arranque copia una plantilla de base
// de datos ya migrada (creada una sola vez por proceso) en vez de aplicar
// todas las migraciones sobre un fichero vacio. De paso se desactiva la
// recarga de configuracion al cambiar los ficheros JSON: cada watcher crea
// una instancia de inotify, y con decenas de factories en paralelo se
// agota el limite de 128 del sistema. Los tests de migraciones y de copias
// de seguridad no usan esta fabrica: siguen con migraciones reales.
public sealed class AsociaWebFactory(string dataPath) : WebApplicationFactory<Program>
{
    // Una plantilla por proceso de tests. El GUID evita que dos procesos en
    // la misma maquina (p. ej. dos agentes en paralelo) se la pisen; la
    // carpeta queda en el temporal del sistema operativo.
    private static readonly Lazy<string> TemplateDatabase = new(
        CreateTemplateDatabase, LazyThreadSafetyMode.ExecutionAndPublication);

    // Un candado por DataPath: dos factories simultaneas sobre la misma
    // carpeta (tests de concurrencia) no deben copiar la plantilla a la vez.
    private static readonly ConcurrentDictionary<string, object> DataPathLocks = new();

    // Web root vacio por defecto: sin wwwroot en el repo, el host usa la
    // raiz de contenido como web root y su proveedor de ficheros vigila
    // recursivamente todo el arbol (bin y obj incluidos) con inotify. Con
    // esta carpeta centinela, el middleware de estaticos no vigila nada
    // (NullFileProvider) salvo que el test fije su propio web root, como
    // hace ApiWebAppTests con UseWebRoot.
    private static readonly string EmptyWebRoot = CreateEmptyWebRoot();

    public FakeTimeProvider Time { get; } = new();

    public FakeEmailTransport Emails { get; } = new();

    public bool UseRealAuthentication { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var path = dataPath;
        EnsureTemplateDatabase(path);
        builder.UseSetting("Asocia:DataPath", path);
        DisableConfigurationReload(builder);
        if (builder.GetSetting(WebHostDefaults.WebRootKey) is null)
        {
            builder.UseWebRoot(EmptyWebRoot);
        }

        builder.ConfigureServices(services =>
        {
            services.AddOptions<StaticFileOptions>().Configure<IWebHostEnvironment>(
                (options, environment) =>
                {
                    if (string.Equals(
                            environment.WebRootPath, EmptyWebRoot, StringComparison.Ordinal))
                    {
                        options.FileProvider = new NullFileProvider();
                    }
                });

            // El proveedor de web root de verdad (con su watcher de inotify
            // sobre la raiz de contenido) nace en CreateBuilder, antes de
            // que cuente nuestro UseWebRoot centinela. Este filtro lo
            // sustituye por NullFileProvider y libera el anterior antes de
            // que se monte el resto de la tubería, solo con el web root
            // centinela: los tests con su propio UseWebRoot no se tocan.
            services.AddSingleton<IStartupFilter, DisableStaticWatchStartupFilter>();
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IEmailTransport>(Emails);
            if (!UseRealAuthentication)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuth.Scheme;
                    options.DefaultChallengeScheme = TestAuth.Scheme;
                    options.DefaultForbidScheme = TestAuth.Scheme;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuth.Scheme, _ => { });
            }
        });
    }

    // Si el DataPath ya tiene su app.db (un segundo arranque sobre la misma
    // carpeta dentro del mismo test), se respeta tal cual: la app aplicara
    // las migraciones que falten y creara la copia de seguridad, como
    // siempre. Solo una carpeta nueva recibe la copia de la plantilla.
    private static void EnsureTemplateDatabase(string dataPath)
    {
        var destination = Path.Combine(dataPath, "app.db");
        var gate = DataPathLocks.GetOrAdd(Path.GetFullPath(dataPath), static _ => new object());
        lock (gate)
        {
            if (File.Exists(destination))
            {
                return;
            }

            Directory.CreateDirectory(dataPath);
            File.Copy(TemplateDatabase.Value, destination);
        }
    }

    // Replica el estado de una base recien creada por DatabaseInitializer:
    // WAL activado y todas las migraciones aplicadas, sin datos. Se deja
    // todo en el fichero principal (checkpoint TRUNCATE) para poder copiar
    // solo app.db, sin el -wal.
    private static string CreateTemplateDatabase()
    {
        var dir = Path.Combine(
            Path.GetTempPath(), "asocia-tests-template", Guid.NewGuid().ToString("N", null));
        Directory.CreateDirectory(dir);
        var dbFile = Path.Combine(dir, "app.db");
        var connectionString = $"Data Source={dbFile};Pooling=False";

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            pragma.ExecuteNonQuery();
        }

        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite(connectionString)
            .Options;
        using (var db = new AsociaDbContext(options))
        {
            db.Database.Migrate();
        }

        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using var checkpoint = connection.CreateCommand();
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            checkpoint.ExecuteNonQuery();
        }

        return dbFile;
    }

    private sealed class DisableStaticWatchStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            var environment = app.ApplicationServices
                .GetRequiredService<IWebHostEnvironment>();
            if (string.Equals(
                    environment.WebRootPath, EmptyWebRoot, StringComparison.Ordinal))
            {
                var previous = environment.WebRootFileProvider;
                environment.WebRootFileProvider = new NullFileProvider();
                (previous as IDisposable)?.Dispose();

                // CreateBuilder tambien registra ese proveedor como el
                // IFileProvider de DI: es la instancia que vigila, asi que
                // se libera igualmente (en este caso no sirve ficheros).
                var diProvider = app.ApplicationServices.GetService<IFileProvider>();
                (diProvider as IDisposable)?.Dispose();

                // Y el de la raiz de contenido, el ultimo que vigila el
                // arbol entero (82 carpetas) recursivamente.
                (environment.ContentRootFileProvider as IDisposable)?.Dispose();
            }

            next(app);
        };
    }

    private static string CreateEmptyWebRoot()
    {
        var dir = Path.Combine(
            Path.GetTempPath(), "asocia-tests-webroot", Guid.NewGuid().ToString("N", null));
        Directory.CreateDirectory(dir);
        return dir;
    }

    // Apaga ReloadOnChange en las fuentes JSON de configuracion: sin el
    // watcher por fichero no se consumen instancias de inotify y nadie
    // recarga la configuracion en mitad de un test. Los UseSetting y el
    // resto de fuentes no cambian.
    private static void DisableConfigurationReload(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            foreach (var source in config.Sources.OfType<JsonConfigurationSource>())
            {
                source.ReloadOnChange = false;
            }
        });
    }
}
