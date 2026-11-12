using Microsoft.Data.Sqlite;

namespace Asocia.Tests.Support;

// Carpeta temporal aislada para los datos de cada test. Al liberar, suelta
// las conexiones de SQLite y borra la carpeta.
public sealed class TempDataPath : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asocia-tests", Guid.NewGuid().ToString("N", null));

    public TempDataPath()
    {
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(Path, recursive: true);
    }
}
