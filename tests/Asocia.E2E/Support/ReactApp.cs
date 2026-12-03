namespace Asocia.E2E.Support;

// Localiza la app de React compilada y decide si los tests E2E que la abren
// pueden ejecutarse. La compila `npm run build` en src/Asocia.Client y deja
// los ficheros en src/Asocia.Web/wwwroot/app (ignorado en git). En CI siempre
// esta compilada porque el workflow compila el cliente antes de dotnet test;
// en local, si falta, los tests de React se saltan con un mensaje claro.
public static class ReactApp
{
    public const string BuildHint = "ejecuta npm run build en src/Asocia.Client";

    // Raiz del repositorio: se sube desde el directorio del ensamblado hasta
    // encontrar Asocia.slnx, como hacen los fixtures de los tests E2E.
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string WebRoot => Path.Combine(RepositoryRoot, "src", "Asocia.Web", "wwwroot");

    public static string BuildDirectory => Path.Combine(WebRoot, "app");

    public static string IndexFile => Path.Combine(BuildDirectory, "index.html");

    public static bool IsClientBuilt => File.Exists(IndexFile);

    public static string SkipReason =>
        IsClientBuilt
            ? ""
            : $"La app de React no esta compilada: {BuildHint} antes de los tests E2E.";

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Asocia.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName
            ?? throw new InvalidOperationException(
                "No se encontro la raiz del repositorio (Asocia.slnx).");
    }
}

// Fact para los tests de la app de React: si el cliente no esta compilado,
// xUnit lo marca como omitido (no como fallo) con el mensaje de ReactApp.
public sealed class ReactFactAttribute : FactAttribute
{
    public ReactFactAttribute()
    {
        if (!ReactApp.IsClientBuilt)
        {
            Skip = ReactApp.SkipReason;
        }
    }
}
