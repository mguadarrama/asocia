using System.Text;
using Asocia.Core.Banking;
using ExcelDataReader;

namespace Asocia.Infrastructure.Banking.Parsers;

// Reads CaixaBank .xls statement exports (old binary BIFF8 format, not .xlsx)
// and delegates the row parsing to CaixaBankRowParser.
public sealed class CaixaBankXlsParser : IBankStatementParser
{
    private static readonly byte[] Ole2Signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private const string TitlePrefix = "Moviments del compte";

    static CaixaBankXlsParser()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public string Key => "caixabank";

    public string DisplayName => "CaixaBank";

    public bool CanParse(string fileName, Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            if (!content.CanSeek)
            {
                return false;
            }

            content.Position = 0;
            Span<byte> header = stackalloc byte[8];
            if (content.Read(header) != 8 || !header.SequenceEqual(Ole2Signature))
            {
                return false;
            }

            content.Position = 0;
            var configuration = new ExcelReaderConfiguration { LeaveOpen = true };
            using var reader = ExcelReaderFactory.CreateReader(content, configuration);
            if (!reader.Read())
            {
                return false;
            }

            var first = reader.GetValue(0)?.ToString();
            return first is not null && first.StartsWith(TitlePrefix, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
        finally
        {
            if (content.CanSeek)
            {
                content.Position = 0;
            }
        }
    }

    public ParsedStatement Parse(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            if (content.CanSeek)
            {
                content.Position = 0;
            }

            using var reader = ExcelReaderFactory.CreateReader(content, new ExcelReaderConfiguration { LeaveOpen = true });
            return new CaixaBankRowParser().Parse(ReadRows(reader));
        }
        catch (Exception ex) when (ex is not BankStatementFormatException and not OutOfMemoryException)
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.NotRecognized,
                "The file is not a readable .xls bank statement.");
        }
    }

    // Lee fila a fila, sin materializar la hoja: para en el final lógico
    // del extracto (primera fila vacía a partir de los movimientos), que es
    // donde el RowParser dejaría de leer igualmente. El número de columnas
    // y de movimientos lo limita el RowParser (Other si se supera).
    private static IEnumerable<object?[]> ReadRows(IExcelDataReader reader)
    {
        var index = 0;
        while (reader.Read())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            yield return values;
            if (index >= 3 && CaixaBankRowParser.IsEmptyRow(values))
            {
                yield break;
            }

            index++;
        }
    }
}
