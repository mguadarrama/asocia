using System.Globalization;
using System.Text;

namespace Asocia.Core.Members;

// Exporta socios a CSV con UTF-8 con BOM y separador `;`, para que
// Excel en espanol lo abra bien (columnas separadas y acentos correctos).
public static class MemberCsvExporter
{
    // La exportación añade Alias, CoHolderName y Notes al final; la
    // importación sigue aceptando ficheros sin esas columnas (ExpectedHeaders
    // no cambia y se leen solo si están presentes).
    public static readonly string[] ExportHeaders =
        [.. MemberCsvParser.ExpectedHeaders, "Alias", "CoHolderName", "Notes"];

    public static byte[] Export(IEnumerable<Member> members)
    {
        ArgumentNullException.ThrowIfNull(members);

        var body = new StringBuilder();
        body.AppendLine(string.Join(";", ExportHeaders));

        foreach (var member in members)
        {
            body.AppendLine(string.Join(";", new[]
            {
                member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "",
                Escape(member.FirstName),
                Escape(member.LastName),
                Escape(member.Email ?? ""),
                Escape(member.Phone ?? ""),
                Escape(member.NationalId ?? ""),
                Escape(member.BirthDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? ""),
                Escape(member.Address?.ReplaceLineEndings(" ") ?? ""),
                Escape(member.JoinedOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
                Escape(member.Alias ?? ""),
                Escape(member.CoHolderName ?? ""),
                Escape(member.Notes?.ReplaceLineEndings(" ") ?? ""),
            }));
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
