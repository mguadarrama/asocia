using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Asocia.E2E.Support;

// Base de los tests E2E de la app de React: arranca Kestrel en un puerto real
// con una base de datos temporal, lanza Chromium y limpia todo al terminar.
// Cada clase deja los ajustes que necesita en Configure y siembra sus datos
// inventados con Seed.
public abstract class ReactTestHost : IAsyncLifetime
{
    protected KestrelFactory Factory { get; private set; } = null!;

    protected IPlaywright Playwright { get; private set; } = null!;

    protected IBrowser Browser { get; private set; } = null!;

    // Termina en "/" para concatenar rutas como $"{BaseUrl}app/login".
    protected string BaseUrl { get; private set; } = "";

    // Con autenticacion real la app usa su cookie; el login con enlace magico
    // la necesita. El atajo por rol (TestAuth) es el camino por defecto.
    protected virtual bool RealAuthentication => false;

    protected virtual void Configure(KestrelFactory factory)
    {
    }

    public virtual async Task InitializeAsync()
    {
        Factory = new KestrelFactory { UseRealAuthentication = RealAuthentication };
        Configure(Factory);

        using var starter = Factory.CreateClient();
        BaseUrl = starter.BaseAddress?.ToString()
            ?? throw new InvalidOperationException("Kestrel no publico su direccion.");

        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Browser = await Playwright.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        Playwright?.Dispose();

        var dataPath = Factory?.DataPath;
        Factory?.Dispose();

        if (dataPath is not null && Directory.Exists(dataPath))
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    protected void Seed(Action<AsociaDbContext> seed)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        seed(db);
    }
}
