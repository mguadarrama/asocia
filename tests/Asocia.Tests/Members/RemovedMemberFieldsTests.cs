using System.Text.RegularExpressions;

namespace Asocia.Tests.Members;

// Tarea 055: BirthDate y Address se borraron del registro de socios por
// minimización de datos. Este test impide que vuelvan a colarse en el
// código, las páginas o los textos. Sólo se saltan las migraciones, que
// tienen que nombrar las columnas para crearlas y quitarlas.
public sealed partial class RemovedMemberFieldsTests
{
    // Ficheros donde `Address` no es la dirección de un socio. La excepción
    // vale solo para `Address`: BirthDate se sigue buscando en todos.
    private static readonly HashSet<string> AddressAllowedIn = new(StringComparer.Ordinal)
    {
        // Dirección de la entidad, que se enseña en la portada pública.
        Path.Combine("Asocia.Web", "Api", "Public", "PublicHomeDtos.cs"),
        // Email del remitente de un justificante (MailboxAddress de MimeKit).
        Path.Combine("Asocia.Infrastructure", "Ledger", "MailKitInboxClient.cs"),
    };

    [Fact]
    public void SourceAndResources_DoNotMentionRemovedMemberFields()
    {
        var root = Path.Combine(RepoRoot(), "src");
        var offenders = new List<string>();

        foreach (var file in SourceFiles(root))
        {
            var text = File.ReadAllText(file);
            var relative = Path.GetRelativePath(root, file);

            if (text.Contains("BirthDate", StringComparison.Ordinal))
            {
                offenders.Add($"{relative}: aparece BirthDate");
            }

            if (AddressAllowedIn.Contains(relative))
            {
                continue;
            }

            foreach (Match match in StandaloneAddress().Matches(text))
            {
                var line = text[..match.Index].Count(c => c == '\n') + 1;
                offenders.Add($"{relative}:{line}: aparece Address");
            }
        }

        Assert.Empty(offenders);
    }

    private static IEnumerable<string> SourceFiles(string root) =>
        Directory
            .EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f =>
                f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".resx", StringComparison.OrdinalIgnoreCase))
            .Where(f => !IsUnder(f, "bin") && !IsUnder(f, "obj") && !IsUnder(f, "Migrations"));

    private static bool IsUnder(string file, string folder) =>
        file
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Contains(folder, StringComparer.OrdinalIgnoreCase);

    // `Address` como palabra suelta: no cuenta ToAddress, FromAddress ni
    // EmailAddress, que son direcciones de correo.
    [GeneratedRegex(@"\bAddress\b")]
    private static partial Regex StandaloneAddress();

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Asocia.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("No se encontro la raiz del repositorio (Asocia.slnx).");
    }
}
