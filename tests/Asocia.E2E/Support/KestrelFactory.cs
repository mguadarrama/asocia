using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Asocia.E2E.Support;

// Fabrica que arranca la app en un puerto real con Kestrel (UseKestrel del
// propio WebApplicationFactory) para que Playwright la abra en un navegador
// de verdad. El DataPath llega a AsociaOptions via UseSetting.
public sealed class KestrelFactory : WebApplicationFactory<Program>
{
    public string DataPath { get; }

    public KestrelFactory(string? dataPath = null)
    {
        DataPath = dataPath
            ?? Path.Combine(Path.GetTempPath(), "asocia-e2e", Guid.NewGuid().ToString("N", null));

        // Puerto 0: el sistema elige un puerto libre al arrancar.
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asocia:DataPath", DataPath);
    }
}
