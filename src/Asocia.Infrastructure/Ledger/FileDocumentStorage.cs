using Asocia.Core.Ledger;
using Asocia.Core.Settings;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Ledger;

// Los justificantes viven en <DataPath>/uploads/documents con el nombre
// aleatorio que genera el caso de uso.
public sealed class FileDocumentStorage(IOptions<AsociaOptions> options) : IDocumentStorage
{
    private string DocumentsDirectory =>
        Path.Combine(options.Value.DataPath, "uploads", "documents");

    public async Task SaveAsync(string storedFileName, byte[] content, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        Directory.CreateDirectory(DocumentsDirectory);
        await using var file = new FileStream(
            PathOf(storedFileName), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await file.WriteAsync(content, ct);
    }

    public Stream? OpenRead(string storedFileName)
    {
        var path = PathOf(storedFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        return new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
    }

    public void DeleteQuietly(string storedFileName)
    {
        try
        {
            var path = PathOf(storedFileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // El registro ya no esta: un fichero que no se puede borrar no
            // puede tumbar la operacion.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // El nombre guardado es el que generamos nosotros. Si alguien lo ha
    // manipulado en la base de datos, no se sale de la carpeta.
    private string PathOf(string storedFileName) =>
        Path.Combine(DocumentsDirectory, Path.GetFileName(storedFileName));
}
