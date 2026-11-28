using System.Globalization;
using System.Text;

namespace Asocia.Core.Members;

// Lectura manual de CSV sin librerias nuevas: separadores `;` o `,` y
// comillas dobles ("" es una comilla literal). Los registros pueden
// ocupar varias lineas si van entre comillas.
public static class MemberCsvParser
{
    public static readonly string[] ExpectedHeaders =
    [
        "MemberNumber", "FirstName", "LastName", "Email", "Phone",
        "NationalId", "JoinedOn",
    ];

    // Columnas opcionales que la exportación añade al final y que la
    // importación usa si están: Alias, CoHolderName y Notes. Cualquier otra
    // columna se ignora (por ejemplo, las de ficheros antiguos).
    public static readonly string[] OptionalHeaders = ["Alias", "CoHolderName", "Notes"];

    public static bool IsKnownHeader(string header) =>
        ExpectedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase)
        || OptionalHeaders.Contains(header, StringComparer.OrdinalIgnoreCase);

    private static readonly Lock ProviderLock = new();
    private static bool _providersRegistered;

    // UTF-8 (con o sin BOM) o Windows-1252, detectada de forma automatica.
    public static string Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        try
        {
            var strict = Encoding.GetEncoding(
                "utf-8",
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback);
            return strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            EnsureProvidersRegistered();
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    private static void EnsureProvidersRegistered()
    {
        lock (ProviderLock)
        {
            if (_providersRegistered)
            {
                return;
            }

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            _providersRegistered = true;
        }
    }

    // El separador se decide por la cabecera: gana `;`, y si no hay, `,`.
    public static char DetectSeparator(string headerLine)
    {
        ArgumentNullException.ThrowIfNull(headerLine);

        var semicolons = headerLine.Count(c => c == ';');
        var commas = headerLine.Count(c => c == ',');
        return semicolons != 0 || commas == 0 ? ';' : ',';
    }

    // Parte el texto en registros y cada registro en campos, respetando
    // las comillas. Devuelve tambien el numero de linea donde empieza
    // cada registro, para los mensajes de error.
    public static List<CsvRecord> SplitRecords(string content, char separator)
    {
        ArgumentNullException.ThrowIfNull(content);

        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordStartLine = 1;
        var hasContent = false;

        void EndField()
        {
            fields.Add(current.ToString());
            current.Clear();
        }

        void EndRecord()
        {
            EndField();
            records.Add(new CsvRecord(recordStartLine, [.. fields]));
            fields.Clear();
        }

        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];
            hasContent = true;

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(c);
                    if (c == '\n')
                    {
                        line++;
                    }
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == separator)
            {
                EndField();
            }
            else if (c == '\r')
            {
                // Se ignora; el '\n' cierra el registro.
            }
            else if (c == '\n')
            {
                EndRecord();
                line++;
                recordStartLine = line;
                hasContent = false;
            }
            else
            {
                current.Append(c);
            }
        }

        if (inQuotes)
        {
            throw new FormatException("El CSV tiene una comilla sin cerrar.");
        }

        if (hasContent || current.Length > 0 || fields.Count > 0)
        {
            EndRecord();
        }

        return records;
    }

    // Recorta los espacios de los campos no entrecomillados (el parser ya
    // quito las comillas, asi que recortar aqui es seguro para este dominio).
    public static string[] TrimFields(string[] fields) =>
        [.. fields.Select(f => f.Trim())];

    public static bool TryParseMemberDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(
            value?.Trim(),
            ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    // La misma normalizacion que el setter de Member.Email.
    public static string? NormalizeEmail(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}
