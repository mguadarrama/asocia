using System.Globalization;
using System.Text;

namespace Asocia.Core.Fees;

// Una fila de la exportacion de deudas, ya con los valores formateados
// para mostrar (fechas dd/MM/yyyy, importes con coma decimal).
public sealed record FeeChargeCsvRow(
    int MemberNumber,
    string MemberName,
    string FeeTypeName,
    string Concept,
    string PeriodStart,
    string PeriodEnd,
    string Amount,
    string Paid,
    string Pending,
    string DueDate,
    string Status);

// Exporta deudas a CSV con el mismo formato que los socios: UTF-8 con BOM
// y separador `;`, para que Excel en espanol lo abra bien.
public static class FeeChargeCsvExporter
{
    public static readonly string[] Headers =
    [
        "MemberNumber", "Member", "FeeType", "Concept", "PeriodStart", "PeriodEnd",
        "Amount", "Paid", "Pending", "DueDate", "Status",
    ];

    public static string FormatDate(DateOnly? date) =>
        date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    public static string FormatAmount(decimal amount) =>
        amount.ToString("F2", new CultureInfo("es-ES"));

    public static byte[] Export(IEnumerable<FeeChargeCsvRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", Headers));

        foreach (var row in rows)
        {
            body.AppendLine(string.Join(";", new[]
            {
                row.MemberNumber.ToString(CultureInfo.InvariantCulture),
                Escape(row.MemberName),
                Escape(row.FeeTypeName),
                Escape(row.Concept),
                Escape(row.PeriodStart),
                Escape(row.PeriodEnd),
                Escape(row.Amount),
                Escape(row.Paid),
                Escape(row.Pending),
                Escape(row.DueDate),
                Escape(row.Status),
            }));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var content = Encoding.UTF8.GetBytes(body.ToString());
        return [.. preamble, .. content];
    }

    private static string Escape(string value)
    {
        // Igual que los socios (OWASP, CSV Injection): la comilla simple
        // inicial convierte en texto lo que Excel leeria como formula.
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
