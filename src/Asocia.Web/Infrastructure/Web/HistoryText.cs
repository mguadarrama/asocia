using System.Globalization;
using System.Text.RegularExpressions;

namespace Asocia.Web.Infrastructure.Web;

// Algunas entradas del historial del socio guardan fechas en ISO en Details
// (por ejemplo «2025-08-01 → 2025-09-15; Voluntary»). El historial ya escrito
// no se toca: al mostrarlo se cambia cada fecha ISO completa por el formato
// unico de la interfaz. Una fecha imposible se deja tal cual.
public static partial class HistoryText
{
    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex IsoDatePattern();

    public static string FormatDates(string? details)
    {
        if (string.IsNullOrEmpty(details))
        {
            return details ?? string.Empty;
        }

        return IsoDatePattern().Replace(details, match =>
            DateOnly.TryParseExact(
                match.Value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date)
                ? DateText.Format(date)
                : match.Value);
    }
}
