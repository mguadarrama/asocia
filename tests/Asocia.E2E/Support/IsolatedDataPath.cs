using Microsoft.Data.Sqlite;

namespace Asocia.E2E.Support;

// Igual que su gemelo en Asocia.Tests: carpeta temporal como DataPath,
// pasada por variable de entorno. Duplicado a proposito para no acoplar
// los dos proyectos de tests entre si.
public sealed class IsolatedDataPath : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asocia-e2e", Guid.NewGuid().ToString("N", null));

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
