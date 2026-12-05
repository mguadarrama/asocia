using System.Globalization;
using System.Text;

namespace Asocia.Core.Ledger;

// Cabeceras del libro diario, ya traducidas al idioma de quien descarga.
public sealed record LedgerExportMovementHeaders(
    string Date,
    string AccountKind,
    string Account,
    string Concept,
    string Amount,
    string Direction,
    string Category,
    string MemberNumber,
    string MemberName,
    string NationalId,
    string Status,
    string FeeReference,
    string SupportingDocument);

// Cabeceras del resumen por categoria.
public sealed record LedgerExportSummaryHeaders(
    string Category,
    string Kind,
    string Amount);

// Valores que no vienen de la base de datos y tambien se traducen.
public sealed record LedgerExportLabels(
    string Bank,
    string Cash,
    string Income,
    string Expense,
    string Classified,
    string Unclassified,
    string MemberFees,
    string Transfer,
    string SupportingDocumentYes,
    string SupportingDocumentNo);

// Exporta el libro diario y el resumen a CSV con el formato de siempre: UTF-8
// con BOM y separador `;`, para que Excel en espanol lo abra bien. Las fechas
// van en dd/MM/yyyy y los importes con coma decimal y sin separador de miles.
//
// Los textos llegan ya traducidos (las cabeceras y los valores sinteticos):
// Core no conoce el idioma. Los importes no se escapan como texto: un gasto
// empieza por «-» y Excel tiene que leerlo como numero, no como formula.
public static class LedgerExportCsvExporter
{
    private static readonly CultureInfo Spanish = new("es-ES");

    public static string FormatDate(DateOnly date) =>
        date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    // Formato personalizado: sin separador de miles (1234,56 y no 1.234,56).
    public static string FormatAmount(decimal amount) =>
        amount.ToString("0.00", Spanish);

    public static byte[] ExportMovements(
        IEnumerable<LedgerExportMovement> rows,
        LedgerExportMovementHeaders headers,
        LedgerExportLabels labels)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(labels);

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", new[]
        {
            headers.Date,
            headers.AccountKind,
            headers.Account,
            headers.Concept,
            headers.Amount,
            headers.Direction,
            headers.Category,
            headers.MemberNumber,
            headers.MemberName,
            headers.NationalId,
            headers.Status,
            headers.FeeReference,
            headers.SupportingDocument,
        }));

        foreach (var row in rows)
        {
            body.AppendLine(string.Join(";", new[]
            {
                Escape(FormatDate(row.Date)),
                Escape(row.AccountKind == LedgerExportAccountKind.Bank
                    ? labels.Bank
                    : labels.Cash),
                Escape(row.AccountName),
                Escape(row.Concept),
                // Numero, nunca texto: no pasa por Escape.
                FormatAmount(row.Amount),
                Escape(row.Direction == LedgerExportDirection.Income
                    ? labels.Income
                    : labels.Expense),
                Escape(row.CategoryName ?? ""),
                row.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                Escape(row.MemberName ?? ""),
                Escape(row.NationalId ?? ""),
                Escape(row.IsClassified ? labels.Classified : labels.Unclassified),
                Escape(row.FeePaymentReference ?? ""),
                Escape(row.SupportingDocumentName ?? labels.SupportingDocumentNo),
            }));
        }

        return WithBom(body);
    }

    public static byte[] ExportSummary(
        IEnumerable<LedgerExportSummaryLine> rows,
        LedgerExportSummaryHeaders headers,
        LedgerExportLabels labels)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(labels);

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", new[]
        {
            headers.Category,
            headers.Kind,
            headers.Amount,
        }));

        foreach (var row in rows)
        {
            var category = row.CategoryKind switch
            {
                LedgerExportCategoryKind.MemberFees => labels.MemberFees,
                LedgerExportCategoryKind.Unclassified => labels.Unclassified,
                _ => row.CategoryName ?? "",
            };

            var kind = row.Kind switch
            {
                LedgerExportSummaryKind.Income => labels.Income,
                LedgerExportSummaryKind.Expense => labels.Expense,
                _ => labels.Transfer,
            };

            body.AppendLine(string.Join(";", new[]
            {
                Escape(category),
                Escape(kind),
                FormatAmount(row.Amount),
            }));
        }

        return WithBom(body);
    }

    private static byte[] WithBom(StringBuilder body)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var content = Encoding.UTF8.GetBytes(body.ToString());
        return [.. preamble, .. content];
    }

    private static string Escape(string value)
    {
        // OWASP (CSV Injection): Excel interpreta como formula toda celda que
        // empiece por =, +, -, @, tabulador o retorno de carro. El apostrofo
        // inicial la convierte en texto (Excel no lo muestra).
        if (value.Length > 0 && IsFormulaStart(value[0]))
        {
            value = "'" + value;
        }

        if (value.Length == 0
            || (value.IndexOfAny([';', ',', '"', '\r', '\n']) < 0
                && !char.IsWhiteSpace(value[0])
                && !char.IsWhiteSpace(value[^1])))
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static bool IsFormulaStart(char c) =>
        c is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n';
}
