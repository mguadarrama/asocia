using Microsoft.Playwright;

namespace Asocia.E2E.Support;

// Trazado de Playwright para depurar tests E2E fallidos, en local y en CI.
//
// Uso en cada test E2E:
//   var page = await browser.NewPageAsync();
//   await using var trace = await PlaywrightTrace.StartAsync(page.Context, nameof(MiTest_ElCaso));
//   ... cuerpo del test ...
//   trace.MarkPassed();
//
// Si el test termina sin llamar a MarkPassed (excepción o aserción fallida),
// al salir del bloque se guarda un trace.zip en el directorio de trazas. Si se
// llama a MarkPassed, la traza se descarta y no ocupa disco. El directorio es
// la variable de entorno PLAYWRIGHT_TRACES_DIR si existe y si no
// TestResults/playwright-traces/ bajo el proyecto Asocia.E2E; el workflow de
// CI sube ese directorio como artifact cuando algo falla.
public sealed class PlaywrightTrace : IAsyncDisposable
{
    public const string DirectoryEnvVar = "PLAYWRIGHT_TRACES_DIR";

    private readonly IBrowserContext _context;
    private readonly string _path;
    private bool _passed;

    private PlaywrightTrace(IBrowserContext context, string path)
    {
        _context = context;
        _path = path;
    }

    public static async Task<PlaywrightTrace> StartAsync(
        IBrowserContext context,
        string testName,
        string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(testName);

        var dir =
            directory
            ?? Environment.GetEnvironmentVariable(DirectoryEnvVar)
            ?? DefaultDirectory;
        Directory.CreateDirectory(dir);

        await context.Tracing.StartAsync(new TracingStartOptions
        {
            Screenshots = true,
            Snapshots = true,
            Sources = true,
        });

        return new PlaywrightTrace(context, Path.Combine(dir, UniqueFileName(testName)));
    }

    public void MarkPassed() => _passed = true;

    public async ValueTask DisposeAsync() =>
        await _context.Tracing.StopAsync(new TracingStopOptions
        {
            Path = _passed ? null : _path,
        });

    private static string DefaultDirectory
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Asocia.E2E.csproj")))
            {
                dir = dir.Parent;
            }

            return Path.Combine(
                dir?.FullName ?? AppContext.BaseDirectory,
                "TestResults",
                "playwright-traces");
        }
    }

    private static string UniqueFileName(string testName)
    {
        var safe = string.Join("_", testName.Split(Path.GetInvalidFileNameChars()));
        return $"{safe}-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.zip";
    }
}
