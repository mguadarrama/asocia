using System.Globalization;
using System.Net;
using System.Text;
using Asocia.Core.Banking;

namespace Asocia.Infrastructure.Banking.Parsers;

// Reads Caixa d'Enginyers statement exports: the file has a .xls extension
// but it is HTML written by OpenOffice (windows-1252), with a single table
// and no new dependency needed to read it.
//
// File layout (rows of the single <table>, numbered from 1):
//   <tr><td></td><td>Número de compte</td><td>ES00 ... (COMPTE CORRENT)</td></tr>
//   <tr><td></td><td>Titulars</td><td>...</td></tr>
//   <tr><td></td><td>Saldo</td><td>1.234,56</td></tr>
//   <tr><td></td><td>Data des de</td><td>dd/MM/yyyy</td></tr>
//   <tr><td></td><td>Data fins a</td><td>dd/MM/yyyy</td></tr>
//   empty row
//   headers: DATA D'OPERACIÓ, CONCEPTE, DATA VALOR, IMPORT, SALDO
//   movements, oldest first, until the first empty row.
public sealed class CaixaEnginyersHtmlParser : IBankStatementParser
{
    public const string ParserKey = "caixa-enginyers";

    private const int MaxMovements = 50_000;

    private const int MaxColumns = 64;

    private const string IbanLabel = "NUMERO DE COMPTE";

    private static readonly string[] DateTextFormats =
        ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy"];

    private static readonly CultureInfo SpanishCulture = new("es-ES");

    static CaixaEnginyersHtmlParser()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public string Key => ParserKey;

    public string DisplayName => "Caixa d'Enginyers";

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
            var bytes = ReadAll(content);
            var html = Decode(bytes);
            if (html.IndexOf("<html", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var text = Normalize(html);
            return text.Contains("DATA D'OPERACIO", StringComparison.Ordinal)
                && text.Contains("CONCEPTE", StringComparison.Ordinal)
                && text.Contains("IMPORT", StringComparison.Ordinal);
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

            return ParseHtml(Decode(ReadAll(content)));
        }
        catch (Exception ex) when (ex is not BankStatementFormatException and not OutOfMemoryException)
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.NotRecognized,
                "The file is not a readable Caixa d'Enginyers statement.");
        }
    }

    private static ParsedStatement ParseHtml(string html)
    {
        var rows = ReadRows(html);
        var headerIndex = rows.FindIndex(row =>
            row.Any(cell => Normalize(cell) == "DATA D'OPERACIO")
            && row.Any(cell => Normalize(cell) == "IMPORT"));
        if (headerIndex < 0)
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.MissingColumn,
                "The statement has no movement header row.");
        }

        var headerRowNumber = headerIndex + 1;
        var columns = ParseHeaders(rows[headerIndex], headerRowNumber);
        var iban = ParseIban(rows, headerIndex);

        var transactions = new List<ParsedTransaction>();
        for (var i = headerIndex + 1; i < rows.Count; i++)
        {
            var row = rows[i];
            if (IsEmptyRow(row))
            {
                break;
            }

            if (row.Length > MaxColumns)
            {
                throw TooWide(i + 1);
            }

            var rowNumber = i + 1;
            var transaction = ParseRow(row, rowNumber, columns);
            var previous = transactions.Count == 0 ? (ParsedTransaction?)null : transactions[^1];
            if (previous is not null && transaction.Balance is not null
                && previous.Balance is not null
                && transaction.Balance != previous.Balance + transaction.Amount)
            {
                throw new BankStatementFormatException(
                    BankStatementErrorCode.Other,
                    $"Row {rowNumber}: the balance does not follow from the previous row.",
                    rowNumber);
            }

            transactions.Add(transaction);
            if (transactions.Count > MaxMovements)
            {
                throw new BankStatementFormatException(
                    BankStatementErrorCode.Other,
                    $"The statement has more than {MaxMovements} movements.");
            }
        }

        return new ParsedStatement(iban, transactions);
    }

    private static BankStatementFormatException TooWide(int rowNumber) =>
        new(
            BankStatementErrorCode.Other,
            $"Row {rowNumber} has more than {MaxColumns} columns.",
            rowNumber);

    private sealed record ColumnMap(int BookingDate, int Concept, int ValueDate, int Amount, int Balance);

    private static ColumnMap ParseHeaders(string[] headerRow, int rowNumber)
    {
        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < headerRow.Length; i++)
        {
            var name = Normalize(headerRow[i]);
            if (name.Length != 0 && !indexes.ContainsKey(name))
            {
                indexes[name] = i;
            }
        }

        return new ColumnMap(
            Required(indexes, "DATA D'OPERACIO", rowNumber),
            Required(indexes, "CONCEPTE", rowNumber),
            Required(indexes, "DATA VALOR", rowNumber),
            Required(indexes, "IMPORT", rowNumber),
            Required(indexes, "SALDO", rowNumber));
    }

    private static int Required(Dictionary<string, int> indexes, string name, int rowNumber)
    {
        if (!indexes.TryGetValue(name, out var index))
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.MissingColumn,
                $"The header row is missing the '{name}' column.",
                rowNumber);
        }

        return index;
    }

    private static string? ParseIban(List<string[]> rows, int headerIndex)
    {
        for (var i = 0; i < headerIndex; i++)
        {
            var row = rows[i];
            if (row.Length < 3 || Normalize(row[1]) != IbanLabel)
            {
                continue;
            }

            var value = row[2];
            var parenthesis = value.IndexOf('(', StringComparison.Ordinal);
            if (parenthesis >= 0)
            {
                value = value[..parenthesis];
            }

            var iban = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            if (iban.Length > 0)
            {
                return iban;
            }
        }

        throw new BankStatementFormatException(
            BankStatementErrorCode.MissingColumn,
            $"The statement is missing the '{IbanLabel}' row.");
    }

    private static ParsedTransaction ParseRow(string[] row, int rowNumber, ColumnMap columns)
    {
        var concept = Cell(row, columns.Concept);
        var separator = concept.IndexOf(':', StringComparison.Ordinal);
        string movement;
        string details;
        if (separator >= 0)
        {
            movement = concept[..separator].Trim();
            details = concept[(separator + 1)..].Trim();
        }
        else
        {
            var space = concept.IndexOf(' ', StringComparison.Ordinal);
            movement = space < 0 ? concept : concept[..space];
            details = space < 0 ? string.Empty : concept[(space + 1)..].Trim();
        }

        return new ParsedTransaction(
            rowNumber,
            ParseDate(Cell(row, columns.BookingDate), rowNumber, "DATA D'OPERACIÓ"),
            ParseDate(Cell(row, columns.ValueDate), rowNumber, "DATA VALOR"),
            movement,
            details,
            ParseAmount(Cell(row, columns.Amount), rowNumber, "IMPORT"),
            ParseAmount(Cell(row, columns.Balance), rowNumber, "SALDO"));
    }

    private static DateOnly ParseDate(string value, int rowNumber, string columnName)
    {
        var trimmed = value.Trim();
        if (trimmed.Length != 0
            && DateOnly.TryParseExact(trimmed, DateTextFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        throw new BankStatementFormatException(
            BankStatementErrorCode.InvalidDate,
            $"Row {rowNumber}: column '{columnName}' is not a valid date.",
            rowNumber);
    }

    private static decimal ParseAmount(string value, int rowNumber, string columnName)
    {
        var cleaned = new string(value.Where(c => !char.IsWhiteSpace(c) && c != '\u20AC').ToArray());
        if (cleaned.Length != 0)
        {
            // Spanish format: '.' is the thousands separator and ',' the
            // decimal one. Without a comma the dots are thousands too.
            cleaned = cleaned.Replace(".", string.Empty, StringComparison.Ordinal)
                .Replace(',', '.');
            if (decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                return amount;
            }
        }

        throw new BankStatementFormatException(
            BankStatementErrorCode.InvalidAmount,
            $"Row {rowNumber}: column '{columnName}' is not a valid amount.",
            rowNumber);
    }

    private static bool IsEmptyRow(string[] row) => row.All(string.IsNullOrWhiteSpace);

    private static string Cell(string[] row, int index) =>
        index >= 0 && index < row.Length ? row[index] : string.Empty;

    // Minimal HTML table reader: rows of <tr>, cells of <td>. It does not
    // need to understand the rest of the document.
    private static List<string[]> ReadRows(string html)
    {
        var rows = new List<string[]>();
        var index = 0;
        while (index < html.Length)
        {
            var open = html.IndexOf("<tr", index, StringComparison.OrdinalIgnoreCase);
            if (open < 0)
            {
                break;
            }

            var openEnd = html.IndexOf('>', open);
            if (openEnd < 0)
            {
                break;
            }

            var close = html.IndexOf("</tr", openEnd, StringComparison.OrdinalIgnoreCase);
            var end = close < 0 ? html.Length : close;
            rows.Add(ReadCells(html[(openEnd + 1)..end]));
            index = close < 0 ? html.Length : close + 4;
        }

        return rows;
    }

    private static string[] ReadCells(string rowHtml)
    {
        var cells = new List<string>();
        var index = 0;
        while (index < rowHtml.Length)
        {
            var open = rowHtml.IndexOf("<td", index, StringComparison.OrdinalIgnoreCase);
            if (open < 0)
            {
                break;
            }

            var openEnd = rowHtml.IndexOf('>', open);
            if (openEnd < 0)
            {
                break;
            }

            var close = rowHtml.IndexOf("</td", openEnd, StringComparison.OrdinalIgnoreCase);
            var end = close < 0 ? rowHtml.Length : close;
            cells.Add(CellText(rowHtml[(openEnd + 1)..end]));
            index = close < 0 ? rowHtml.Length : close + 5;
        }

        return cells.ToArray();
    }

    // Decodes entities, drops inner tags and collapses the whitespace the
    // editor leaves inside the cells.
    private static string CellText(string inner)
    {
        var text = new StringBuilder(inner.Length);
        var index = 0;
        while (index < inner.Length)
        {
            var open = inner.IndexOf('<', index);
            if (open < 0)
            {
                text.Append(inner, index, inner.Length - index);
                break;
            }

            text.Append(inner, index, open - index);
            var close = inner.IndexOf('>', open);
            if (close < 0)
            {
                break;
            }

            var tag = inner[(open + 1)..close].TrimStart('/').Trim();
            if (tag.StartsWith("br", StringComparison.OrdinalIgnoreCase)
                || tag.StartsWith("p", StringComparison.OrdinalIgnoreCase)
                || tag.StartsWith("div", StringComparison.OrdinalIgnoreCase))
            {
                text.Append(' ');
            }

            index = close + 1;
        }

        var decoded = WebUtility.HtmlDecode(text.ToString());
        var collapsed = new StringBuilder(decoded.Length);
        var inSpace = false;
        foreach (var c in decoded)
        {
            if (char.IsWhiteSpace(c))
            {
                inSpace = true;
                continue;
            }

            if (inSpace && collapsed.Length > 0)
            {
                collapsed.Append(' ');
            }

            inSpace = false;
            collapsed.Append(c);
        }

        return collapsed.ToString();
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var withoutAccents = new StringBuilder(value.Length);
        foreach (var c in value.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                withoutAccents.Append(c);
            }
        }

        return withoutAccents.ToString().ToUpperInvariant();
    }

    private static byte[] ReadAll(Stream content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    // The meta tag declares the charset (windows-1252 in the real files).
    private static string Decode(byte[] bytes)
    {
        var encoding = DetectEncoding(bytes);
        return encoding.GetString(bytes);
    }

    private static Encoding DetectEncoding(byte[] bytes)
    {
        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
        var marker = head.IndexOf("charset=", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            var start = marker + "charset=".Length;
            var end = start;
            while (end < head.Length && (char.IsLetterOrDigit(head[end]) || head[end] is '-' or '_'))
            {
                end++;
            }

            var name = head[start..end].Trim();
            if (name.Length != 0)
            {
                try
                {
                    return Encoding.GetEncoding(name);
                }
                catch (ArgumentException)
                {
                    // Unknown charset: fall back to the documented default.
                }
            }
        }

        return Encoding.GetEncoding(1252);
    }
}
