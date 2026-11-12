using Microsoft.Data.Sqlite;

namespace Asocia.Tests.Support;

// Carpeta temporal aislada como DataPath de la app en los tests.
// La ruta se pasa por variable de entorno (Asocia__DataPath) porque
// WebApplicationFactory no propaga ConfigureAppConfiguration al
// WebApplicationBuilder de la app. Al liberar, restaura el entorno,
// suelta las conexiones de SQLite y borra la carpeta.
public sealed class IsolatedDataPath : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asocia-tests", Guid.NewGuid().ToString("N", null));

    private readonly string? _previous;

    public IsolatedDataPath()
    {
        Directory.CreateDirectory(Path);
        _previous = Environment.GetEnvironmentVariable("Asocia__DataPath");
        Environment.SetEnvironmentVariable("Asocia__DataPath", Path);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("Asocia__DataPath", _previous);
        SqliteConnection.ClearAllPools();
        Directory.Delete(Path, recursive: true);
    }
}
