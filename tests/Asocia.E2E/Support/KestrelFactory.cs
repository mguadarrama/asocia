using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.E2E.Support;

// Fabrica que arranca la app en un puerto real con Kestrel (UseKestrel del
// propio WebApplicationFactory) para que Playwright la abra en un navegador
// de verdad. El DataPath llega a AsociaOptions via UseSetting. Registra el
// mismo esquema de autenticacion de test que Asocia.Tests.
public sealed class KestrelFactory : WebApplicationFactory<Program>
{
    public string DataPath { get; }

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
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuth.Scheme;
                options.DefaultChallengeScheme = TestAuth.Scheme;
                options.DefaultForbidScheme = TestAuth.Scheme;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuth.Scheme, _ => { });
        });
    }
}
