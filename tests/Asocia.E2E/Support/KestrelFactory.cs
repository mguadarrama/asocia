using Asocia.Core.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.E2E.Support;

// Transporte falso que guarda los emails en memoria para los tests.
// (Duplicado del de Asocia.Tests: cada proyecto de tests tiene el suyo,
// porque Asocia.E2E no referencia a Asocia.Tests.)
public sealed class FakeEmailTransport : IEmailTransport
{
    private readonly Lock _lock = new();
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_lock)
            {
                return _sent.ToList();
            }
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _sent.Add(message);
        }

        return Task.CompletedTask;
    }
}

// TimeProvider controlable a mano.
// (Duplicado del de Asocia.Tests: cada proyecto de tests tiene el suyo.)
public sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public FakeTimeProvider()
        : this(new DateTimeOffset(2027, 4, 1, 12, 0, 0, TimeSpan.Zero))
    {
    }

    public override DateTimeOffset GetUtcNow() => _now;

    public void SetUtcNow(DateTimeOffset value) => _now = value;

    public void Advance(TimeSpan delta) => _now += delta;
}

// Fabrica que arranca la app en un puerto real con Kestrel (UseKestrel del
// propio WebApplicationFactory) para que Playwright la abra en un navegador
// de verdad. El DataPath llega a AsociaOptions via UseSetting. Registra un
// FakeTimeProvider propio y un FakeEmailTransport en memoria, como
// Asocia.Tests. Salvo que UseRealAuthentication sea true, registra el mismo
// esquema de autenticacion de test que Asocia.Tests; con autenticacion real
// la app usa su cookie.
public sealed class KestrelFactory : WebApplicationFactory<Program>
{
    public string DataPath { get; }

    public FakeTimeProvider Time { get; } = new();

    public FakeEmailTransport Emails { get; } = new();

    public bool UseRealAuthentication { get; set; }

    // Ajustes por test (por ejemplo, Email:Smtp:Host para el enlace magico).
    // Se aplican con UseSetting al construir el host, como en Asocia.Tests.
    public Dictionary<string, string?> Settings { get; } = new();

    public KestrelFactory(string? dataPath = null)
    {
        DataPath =
            dataPath
            ?? Path.Combine(Path.GetTempPath(), "asocia-e2e", Guid.NewGuid().ToString("N", null));

        // Puerto 0: el sistema elige un puerto libre al arrancar.
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asocia:DataPath", DataPath);

        // Sin recarga al cambiar los JSON: cada watcher consume una
        // instancia de inotify (limite tipico de 128 por usuario) y en los
        // tests nadie edita la configuracion con la app arrancada.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            foreach (var source in config.Sources.OfType<JsonConfigurationSource>())
            {
                source.ReloadOnChange = false;
            }
        });

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        // La app de React compilada vive en src/Asocia.Web/wwwroot/app. Se fija
        // como web root con ruta absoluta para que la sirva tambien cuando el
        // proceso de test se ejecute desde otra carpeta.
        var webRoot = Path.Combine(ReactApp.RepositoryRoot, "src", "Asocia.Web", "wwwroot");
        if (Directory.Exists(webRoot))
        {
            builder.UseWebRoot(webRoot);
        }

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
}
