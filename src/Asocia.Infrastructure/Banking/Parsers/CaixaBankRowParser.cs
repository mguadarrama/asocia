using System.Globalization;
using System.Text;
using Asocia.Core.Banking;

namespace Asocia.Infrastructure.Banking.Parsers;

// Parses CaixaBank statement rows already read from the .xls file.
// Rows arrive streaming (IEnumerable): the reader stops at the logical end
// of the statement, so huge files are never fully materialized.
// Limits (BankStatementErrorCode.Other, with a translatable message):
// at most 50.000 movements and 64 columns per row.
//
// File layout (1-based row numbers, which are reported in errors):
//   Row 1: "Moviments del compte <IBAN> (CCC: ...)"
//   Row 2: "Imports expressats en euros"
//   Row 3: headers (Data, Data valor, Moviment, Mes dades, Import, Saldo)
//   Row 4+: movements, newest first, until the first empty row.
public sealed class CaixaBankRowParser
{
    public const int MaxMovements = 50_000;

    public const int MaxColumns = 64;
    private const string TitlePrefix = "Moviments del compte";

    private static readonly string[] DateTextFormats = ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd"];

    private static readonly CultureInfo SpanishCulture = new("es-ES");

    public ParsedStatement Parse(IEnumerable<object?[]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        using var enumerator = rows.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.EmptyStatement,
                "The statement has no rows.");
        }

        var title = enumerator.Current;
        if (title.Length > MaxColumns)
        {
            throw TooWide(1);
        }

        var iban = ParseIban(Cell(title, 0));

        if (!enumerator.MoveNext())
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.EmptyStatement,
                "The statement has no header row.");
        }

        if (!enumerator.MoveNext())
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.EmptyStatement,
                "The statement has no header row.");
        }

        var headers = enumerator.Current;
        if (headers.Length > MaxColumns)
        {
            throw TooWide(3);
        }

        var columns = ParseHeaders(headers);

        var transactions = new List<ParsedTransaction>();
        var rowNumber = 4;
        foreach (var row in Remaining(enumerator))
        {
            if (IsEmptyRow(row))
            {
                break;
            }

            if (row.Length > MaxColumns)
            {
                throw TooWide(rowNumber);
            }

            transactions.Add(ParseRow(row, rowNumber, columns));
            rowNumber++;
            if (transactions.Count > MaxMovements)
            {
                throw new BankStatementFormatException(
                    BankStatementErrorCode.Other,
                    $"The statement has more than {MaxMovements} movements.");
            }
        }

        return new ParsedStatement(iban, transactions);
    }

    private static IEnumerable<object?[]> Remaining(IEnumerator<object?[]> enumerator)
    {
        while (enumerator.MoveNext())
        {
            yield return enumerator.Current;
        }
    }

    internal static bool IsEmptyRow(object?[] row) => row.All(IsBlank);

    private static BankStatementFormatException TooWide(int rowNumber) =>
        new(
            BankStatementErrorCode.Other,
            $"Row {rowNumber} has more than {MaxColumns} columns.",
            rowNumber);

    private sealed record ColumnMap(int BookingDate, int ValueDate, int Movement, int Details, int Amount, int Balance);

    private static ColumnMap ParseHeaders(object?[] headerRow)
    {
        const int rowNumber = 3;
        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < headerRow.Length; i++)
        {
            var name = NormalizeHeader(headerRow[i]?.ToString());
            if (!string.IsNullOrEmpty(name) && !indexes.ContainsKey(name))
            {
                indexes[name] = i;
            }
        }

        return new ColumnMap(
            Required(indexes, "data", "Data", rowNumber),
            Required(indexes, "data valor", "Data valor", rowNumber),
            Required(indexes, "moviment", "Moviment", rowNumber),
            Required(indexes, "mes dades", "Mes dades", rowNumber),
            Required(indexes, "import", "Import", rowNumber),
            Optional(indexes, "saldo"));
    }

    private static int Required(Dictionary<string, int> indexes, string normalized, string display, int rowNumber)
    {
        if (!indexes.TryGetValue(normalized, out var index))
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.MissingColumn,
                $"The header row is missing the '{display}' column.",
                rowNumber);
        }

        return index;
    }

    private static int Optional(Dictionary<string, int> indexes, string normalized) =>
        indexes.TryGetValue(normalized, out var index) ? index : -1;

    private static ParsedTransaction ParseRow(object?[] row, int rowNumber, ColumnMap columns) =>
        new(
            rowNumber,
            ParseDate(Cell(row, columns.BookingDate), rowNumber, "Data"),
            ParseDate(Cell(row, columns.ValueDate), rowNumber, "Data valor"),
            Text(Cell(row, columns.Movement)),
            Text(Cell(row, columns.Details)),
            ParseAmount(Cell(row, columns.Amount), rowNumber, "Import", required: true)!.Value,
            columns.Balance < 0 ? null : ParseAmount(Cell(row, columns.Balance), rowNumber, "Saldo", required: false));

    private static string? ParseIban(object? titleCell)
    {
        var title = titleCell?.ToString()?.Trim() ?? string.Empty;
        if (!title.StartsWith(TitlePrefix, StringComparison.Ordinal))
        {
            throw new BankStatementFormatException(
                BankStatementErrorCode.NotRecognized,
                $"Row 1 does not start with '{TitlePrefix}'.",
                1);
        }

        var rest = title[TitlePrefix.Length..].Trim();
        var ccc = rest.IndexOf("(CCC", StringComparison.Ordinal);
        if (ccc >= 0)
        {
            rest = rest[..ccc].Trim();
        }

        var iban = new string(rest.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return iban.Length == 0 ? null : iban;
    }

    internal static DateOnly ParseDate(object? value, int rowNumber, string columnName)
    {
        switch (value)
        {
            case null:
            case DBNull:
                break;
            case DateOnly date:
                return date;
            case DateTime dateTime:
                return DateOnly.FromDateTime(dateTime);
            case string text:
                if (TryParseDateText(text, out var parsed))
                {
                    return parsed;
                }

                break;
            case IConvertible convertible
                when convertible.GetTypeCode() is not TypeCode.Boolean and not TypeCode.Char and not TypeCode.String:
                try
                {
                    return DateOnly.FromDateTime(DateTime.FromOADate(convertible.ToDouble(CultureInfo.InvariantCulture)));
                }
                catch (ArgumentException)
                {
                    break;
                }

            default:
                break;
        }

        throw new BankStatementFormatException(
            BankStatementErrorCode.InvalidDate,
            $"Row {rowNumber}: column '{columnName}' is not a valid date.",
            rowNumber);
    }

    private static bool TryParseDateText(string text, out DateOnly date)
    {
        var trimmed = text.Trim();
        if (trimmed.Length != 0)
        {
            if (DateOnly.TryParseExact(trimmed, DateTextFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return true;
            }

            if (DateOnly.TryParse(trimmed, SpanishCulture, DateTimeStyles.None, out date))
            {
                return true;
            }
        }

        date = default;
        return false;
    }

    internal static decimal? ParseAmount(object? value, int rowNumber, string columnName, bool required)
    {
        switch (value)
        {
            case null:
            case DBNull:
                break;
            case decimal amount:
                return amount;
            case string text:
                if (TryParseAmountText(text, out var parsed))
                {
                    return parsed;
                }

                break;
            case DateTime:
            case bool:
            case char:
                break;
            case IConvertible convertible:
                try
                {
                    return convertible.ToDecimal(CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
                {
                    break;
                }

            default:
                break;
        }

        if (!required && IsBlank(value))
        {
            return null;
        }

        throw new BankStatementFormatException(
            BankStatementErrorCode.InvalidAmount,
            $"Row {rowNumber}: column '{columnName}' is not a valid amount.",
            rowNumber);
    }

    private static bool TryParseAmountText(string text, out decimal amount)
    {
        var cleaned = new string(text.Where(c => !char.IsWhiteSpace(c) && c != '\u20AC').ToArray());
        if (cleaned.Length == 0)
        {
            amount = default;
            return false;
        }

        // Spanish format uses '.' for thousands and ',' for decimals.
        // Without a comma, the dot (if any) is the decimal separator.
        if (cleaned.Contains(',', StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private static bool IsBlank(object? value) =>
        value is null or DBNull || (value is string text && string.IsNullOrWhiteSpace(text));

    private static object? Cell(object?[] row, int index) =>
        index < 0 || index >= row.Length ? null : row[index] is DBNull ? null : row[index];

    private static string Text(object? value) => value?.ToString()?.Trim() ?? string.Empty;

    private static string NormalizeHeader(string? value)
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

        return withoutAccents.ToString().ToLowerInvariant();
    }
}
