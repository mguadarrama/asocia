using System.Globalization;
using System.Text;

namespace Asocia.Core.Members;

// Exporta socios a CSV con UTF-8 con BOM y separador `;`, para que
// Excel en espanol lo abra bien (columnas separadas y acentos correctos).
public static class MemberCsvExporter
{
    // La exportación añade las columnas opcionales al final; la importación
    // las usa si están y acepta cualquier otra sin importarla.
    public static readonly string[] ExportHeaders =
        [.. MemberCsvParser.ExpectedHeaders, .. MemberCsvParser.OptionalHeaders];

    public static byte[] Export(IEnumerable<Member> members)
    {
        ArgumentNullException.ThrowIfNull(members);

        return Export(members.Select(m => new MemberExportRow
        {
            MemberNumber = m.MemberNumber,
            FirstName = m.FirstName,
            LastName = m.LastName,
            Email = m.Email,
            Phone = m.Phone,
            NationalId = m.NationalId,
            JoinedOn = m.JoinedOn,
            LeftOn = m.LeftOn,
            Alias = m.Alias,
            CoHolderName = m.CoHolderName,
            Notes = m.Notes,
        }));
    }

    // Misma exportación desde las filas de lectura del servicio, sin pasar
    // por la entidad Member.
    public static byte[] Export(IEnumerable<MemberExportRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", ExportHeaders));

        foreach (var row in rows)
        {
            body.AppendLine(string.Join(";", new[]
            {
                row.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                Escape(row.FirstName),
                Escape(row.LastName),
                Escape(row.Email ?? ""),
                Escape(row.Phone ?? ""),
                Escape(row.NationalId ?? ""),
                Escape(row.JoinedOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
                Escape(row.Alias ?? ""),
                Escape(row.CoHolderName ?? ""),
                Escape(row.Notes?.ReplaceLineEndings(" ") ?? ""),
            }));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var content = Encoding.UTF8.GetBytes(body.ToString());
        return [.. preamble, .. content];
    }

    // La exportación del registro de socios lleva solo lo necesario para
    // gestionar socios: número, nombre, apellidos, email, teléfono, alta y
    // estado. Ni notas, ni alias, ni DNI, ni historial (minimización).
    public static readonly string[] RegisterExportHeaders =
        ["MemberNumber", "FirstName", "LastName", "Email", "Phone", "JoinedOn", "Status"];

    // Columna que solo aparece con las cooperativas (capital social activo).
    public const string CapitalHeader = "Capital";

    // includeCapital lo decide el endpoint segun el tipo de entidad: asi el
    // CSV de una asociacion es exactamente el de siempre.
    public static byte[] ExportRegister(
        IEnumerable<MemberExportRow> rows, bool includeCapital = false)
    {
        ArgumentNullException.ThrowIfNull(rows);

        string[] headers = includeCapital
            ? [.. RegisterExportHeaders, CapitalHeader]
            : RegisterExportHeaders;

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", headers));

        foreach (var row in rows)
        {
            var fields = new List<string>
            {
                row.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                Escape(row.FirstName),
                Escape(row.LastName),
                Escape(row.Email ?? ""),
                Escape(row.Phone ?? ""),
                Escape(row.JoinedOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
                row.LeftOn is null ? "active" : "left",
            };

            if (includeCapital)
            {
                // El saldo es la suma de los movimientos; sin movimientos es 0.
                fields.Add((row.CapitalBalance ?? 0m).ToString("0.00", CultureInfo.InvariantCulture));
            }

            body.AppendLine(string.Join(";", fields));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var content = Encoding.UTF8.GetBytes(body.ToString());
        return [.. preamble, .. content];
    }

    private static string Escape(string value)
    {
        // OWASP (CSV Injection): Excel interpreta como formula toda celda
        // que empiece por =, +, -, @, tabulador o retorno de carro. El
        // apostrofo inicial la convierte en texto (Excel no lo muestra).
        // Un telefono como "+34 ..." tambien lo lleva, y esta bien.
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
