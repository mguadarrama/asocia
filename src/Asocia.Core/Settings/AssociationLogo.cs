namespace Asocia.Core.Settings;

// Validación del logo de la asociación: solo PNG, JPEG o SVG, de 1 MB
// como máximo. La firma del fichero manda, no la extensión: un .exe
// renombrado a .png se rechaza.
public static class AssociationLogo
{
    public const long MaxBytes = 1024 * 1024;

    public const string PngContentType = "image/png";

    public const string JpegContentType = "image/jpeg";

    public const string SvgContentType = "image/svg+xml";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool IsAllowedExtension(string extension) =>
        string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
        || string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
        || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
        || string.Equals(extension, ".svg", StringComparison.OrdinalIgnoreCase);

    // Devuelve el tipo de contenido si la firma coincide con la extensión.
    // Null cuando el fichero no es un logo válido.
    public static string? DetectContentType(string fileName, ReadOnlySpan<byte> content)
    {
        var extension = Path.GetExtension(fileName);
        if (!IsAllowedExtension(extension))
        {
            return null;
        }

        if (HasPngSignature(content))
        {
            return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) ? PngContentType : null;
        }

        if (HasJpegSignature(content))
        {
            return string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                ? JpegContentType
                : null;
        }

        if (string.Equals(extension, ".svg", StringComparison.OrdinalIgnoreCase) && LooksLikeSvg(content))
        {
            return SvgContentType;
        }

        return null;
    }

    public static string ExtensionForContentType(string contentType) =>
        contentType switch
        {
            PngContentType => ".png",
            JpegContentType => ".jpg",
            SvgContentType => ".svg",
            _ => ".bin",
        };

    private static bool HasPngSignature(ReadOnlySpan<byte> content) =>
        content.Length >= PngSignature.Length && content[..PngSignature.Length].SequenceEqual(PngSignature);

    private static bool HasJpegSignature(ReadOnlySpan<byte> content) =>
        content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;

    // Un SVG es texto XML que empieza por <svg (con cabecera <?xml
    // opcional). Basta con mirar el principio para rechazar binarios.
    private static bool LooksLikeSvg(ReadOnlySpan<byte> content)
    {
        if (content.Length == 0 || content.Length > MaxBytes)
        {
            return false;
        }

        var head = System.Text.Encoding.UTF8.GetString(content[..Math.Min(content.Length, 2048)]);
        var trimmed = head.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return trimmed.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && trimmed.Contains("<svg", StringComparison.OrdinalIgnoreCase));
    }
}
