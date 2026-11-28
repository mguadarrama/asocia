using System.Globalization;

namespace Asocia.Web.Pages.Fees;

// Lectura y escritura de importes en formularios. El importe viaja como
// texto para aceptar tanto la coma como el punto ("12,50" y "12.50").
// Viene de FeeTypeInput: se mueve aqui para reutilizarlo en las cuotas.
public static class MoneyText
{
    // Acepta "12,50" y "12.50". Si el texto trae coma, los puntos se leen
    // como separadores de miles ("1.234,56").
    public static bool TryParse(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = text.Trim().Replace("€", "", StringComparison.Ordinal).Replace('\u00a0', ' ').Replace(" ", "", StringComparison.Ordinal);
        if (normalized.Length == 0)
        {
            return false;
        }

        if (normalized.Contains(',', StringComparison.Ordinal))
        {
            normalized = normalized.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
        }

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    public static string Format(decimal amount) =>
        amount.ToString("N2", CultureInfo.CurrentCulture);

    public static int DecimalPlaces(decimal amount)
    {
        var bits = decimal.GetBits(amount);
        return (bits[3] >> 16) & 0x7f;
    }
}
