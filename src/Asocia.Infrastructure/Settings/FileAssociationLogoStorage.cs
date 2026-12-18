using Asocia.Core.Settings;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Settings;

// El logo vive en <DataPath>/uploads, donde lo busca el endpoint que lo
// sirve (/settings/logo).
public sealed class FileAssociationLogoStorage(IOptions<AsociaOptions> options)
    : IAssociationLogoStorage
{
    private string Uploads => Path.Combine(options.Value.DataPath, "uploads");

    public async Task SaveAsync(string fileName, byte[] content, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(content);
        if (fileName != Path.GetFileName(fileName))
        {
            throw new ArgumentException("El nombre del logo no puede llevar carpetas.", nameof(fileName));
        }

        var uploads = Uploads;
        Directory.CreateDirectory(uploads);
        await File.WriteAllBytesAsync(Path.Combine(uploads, fileName), content, ct);
    }

    public void DeleteQuietly(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName) || fileName != Path.GetFileName(fileName))
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(Uploads, fileName));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
