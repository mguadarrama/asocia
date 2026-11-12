using Microsoft.AspNetCore.Mvc.Testing;

namespace Asocia.E2E.Support;

// Fabrica que arranca la app en un puerto real con Kestrel (UseKestrel del
// propio WebApplicationFactory) para que Playwright la abra en un navegador
// de verdad. El DataPath llega por variable de entorno (ver IsolatedDataPath).
public sealed class KestrelFactory : WebApplicationFactory<Program>
{
    public KestrelFactory()
    {
        // Puerto 0: el sistema elige un puerto libre al arrancar.
        UseKestrel(0);
    }
}
