using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Asocia.Core.Banking;

// Huella que identifica un movimiento dentro de una cuenta: dos extractos
// que se solapan contienen los mismos movimientos con la misma huella, asi
// que la importacion puede saltarse los duplicados.
//
// Formato: SHA-256 (hex) de
// IBAN | BookingDate | ValueDate | Amount (en centimos) | Balance (en
// centimos o vacio) | Movement normalizado | Details normalizado | n.
//
// Normalizar es: quitar los espacios de los extremos, juntar los espacios
// repetidos en uno y pasar a mayusculas sin acentos. "n" es el numero de
// ocurrencia (0, 1, 2...) de esa misma combinacion dentro del mismo fichero:
// sirve para que dos movimientos identicos de un mismo extracto no se
// confundan, y como cada extracto lista los movimientos en el mismo orden,
// el mismo movimiento recibe la misma "n" en dos extractos que se solapan.
public static partial class TransactionFingerprint
{
    public static string Compute(
        string iban,
        DateOnly bookingDate,
        DateOnly valueDate,
        decimal amount,
        decimal? balance,
        string movement,
        string details,
        int occurrence)
    {
        ArgumentNullException.ThrowIfNull(iban);
        ArgumentNullException.ThrowIfNull(movement);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentOutOfRangeException.ThrowIfNegative(occurrence);

        var payload = string.Join(
            "|",
            NormalizeIban(iban),
            bookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            valueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ToCents(amount).ToString(CultureInfo.InvariantCulture),
            balance.HasValue ? ToCents(balance.Value).ToString(CultureInfo.InvariantCulture) : string.Empty,
            Normalize(movement),
            Normalize(details),
            occurrence.ToString(CultureInfo.InvariantCulture));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var collapsed = WhitespaceRegex().Replace(value.Trim(), " ");
        var upper = collapsed.ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(upper.Length);
        foreach (var c in upper)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    public static string NormalizeIban(string iban) =>
        new string(iban.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    // Igual que MoneyCentsConverter: redondeo bancario a 2 decimales.
    public static long ToCents(decimal amount) =>
        (long)Math.Round(amount * 100, MidpointRounding.ToEven);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
