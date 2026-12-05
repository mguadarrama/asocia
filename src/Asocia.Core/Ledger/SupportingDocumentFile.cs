namespace Asocia.Core.Ledger;

// Limites y tipos permitidos de los justificantes. La comprobacion es por la
// firma del fichero (los primeros bytes), no por la extension ni por el
// Content-Type que manda el navegador: un .pdf que en realidad es HTML se
// rechaza.
public static class SupportingDocumentFile
{
    public const long DefaultMaxBytes = 10 * 1024 * 1024;

    // Cabecera suficiente para reconocer todos los formatos admitidos.
    public const int HeaderBytes = 32;

    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Heic = "image/heic";
    public const string Webp = "image/webp";

    private static readonly string[] AllowedContentTypes = [Pdf, Jpeg, Png, Heic, Webp];

    private static readonly string[] HeicBrands =
        ["heic", "heix", "hevc", "hevx", "mif1", "msf1"];

    public static bool IsAllowed(string contentType) =>
        AllowedContentTypes.Contains(contentType, StringComparer.Ordinal);

    // Tipo real del fichero segun su firma, o null si no es un tipo admitido.
    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (StartsWith(header, [0x25, 0x50, 0x44, 0x46, 0x2D]))
        {
            // %PDF-
            return Pdf;
        }

        if (StartsWith(header, [0xFF, 0xD8, 0xFF]))
        {
            return Jpeg;
        }

        if (StartsWith(header, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return Png;
        }

        if (header.Length >= 12
            && header[0] == 0x52 && header[1] == 0x49
            && header[2] == 0x46 && header[3] == 0x46
            && header[8] == 0x57 && header[9] == 0x45
            && header[10] == 0x42 && header[11] == 0x50)
        {
            // RIFF....WEBP
            return Webp;
        }

        if (IsHeic(header))
        {
            return Heic;
        }

        return null;
    }

    // Extension para el fichero en disco a partir del tipo detectado. Nunca
    // sale del nombre original.
    public static string ExtensionFor(string contentType) => contentType switch
    {
        Pdf => ".pdf",
        Jpeg => ".jpg",
        Png => ".png",
        Heic => ".heic",
        Webp => ".webp",
        _ => throw new ArgumentException(
            "El tipo de fichero no es un justificante admitido.", nameof(contentType)),
    };

    // Los tipos admitidos son PDF e imagenes: se pueden ver dentro del
    // navegador sin ejecutar nada. El resto, si algun dia se admite, se
    // descargaria como adjunto.
    public static bool IsInline(string contentType) =>
        contentType is Pdf or Jpeg or Png or Heic or Webp;

    private static bool StartsWith(ReadOnlySpan<byte> header, ReadOnlySpan<byte> signature)
    {
        if (header.Length < signature.Length)
        {
            return false;
        }

        for (var index = 0; index < signature.Length; index++)
        {
            if (header[index] != signature[index])
            {
                return false;
            }
        }

        return true;
    }

    // ISO BMFF: en los bytes 4..7 va "ftyp" y en 8..11 la marca principal.
    private static bool IsHeic(ReadOnlySpan<byte> header)
    {
        if (header.Length < 12
            || header[4] != 0x66 || header[5] != 0x74
            || header[6] != 0x79 || header[7] != 0x70)
        {
            return false;
        }

        var brand = System.Text.Encoding.ASCII.GetString(header.Slice(8, 4));
        return HeicBrands.Contains(brand, StringComparer.Ordinal);
    }
}
