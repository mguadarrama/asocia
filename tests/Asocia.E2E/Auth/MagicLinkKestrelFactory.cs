using Asocia.Core.Email;
using Asocia.E2E.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.E2E.Auth;

// Fabrica local del modulo Auth: como KestrelFactory pero con ajustes por
// test (la carpeta Support es un contrato compartido y no se toca, y el
// WithWebHostBuilder no arranca el servidor Kestrel de la delegada).
// Arranca la app en un puerto real con Kestrel para Playwright, con
// autenticacion real (la cookie de la app), FakeEmailTransport en memoria
// y FakeTimeProvider propio.
public sealed class MagicLinkKestrelFactory : WebApplicationFactory<Program>
{
    public string DataPath { get; }

    public FakeTimeProvider Time { get; } = new();

    public FakeEmailTransport Emails { get; } = new();

    public Dictionary<string, string?> Settings { get; } = new();

    public MagicLinkKestrelFactory()
    {
        DataPath = Path.Combine(Path.GetTempPath(), "asocia-e2e", Guid.NewGuid().ToString("N", null));

        // Puerto 0: el sistema elige un puerto libre al arrancar.
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asocia:DataPath", DataPath);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IEmailTransport>(Emails);
        });
    }
}
