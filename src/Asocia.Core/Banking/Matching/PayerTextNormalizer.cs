using System.Globalization;
using System.Text;

namespace Asocia.Core.Banking.Matching;

// Normalización del texto del banco para compararlo sin depender de
// mayúsculas, acentos ni signos. La usan el emparejador y el servicio que
// aprende alias, para que lo guardado y lo comparado coincidan siempre.
public static class PayerTextNormalizer
{
    private static readonly HashSet<string> Stopwords =
        new(MatchingStopwords.Words, StringComparer.Ordinal);

    private static readonly HashSet<string> MovementWords =
        new(MatchingStopwords.MovementWords, StringComparer.Ordinal);

    // Mayúsculas, sin acentos, con Ñ convertida en N.
    public static string Normalize(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var kept = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                kept.Append(ch);
            }
        }

        return kept.ToString().ToUpperInvariant();
    }

    // Tokens en mayúsculas sin acentos, partidos por cualquier cosa que no
    // sea letra o dígito.
    public static IReadOnlyList<string> Tokenize(string text)
    {
        var normalized = Normalize(text);
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    // Tokens del texto sin las palabras de tipo de movimiento ni vacías.
    public static IReadOnlyList<string> SignificantTokens(string text) =>
        Tokenize(text).Where(t => !Stopwords.Contains(t)).ToList();

    // Texto del ordenante tal como se aprende como alias: Movement y
    // Details juntos, normalizados y sin palabras de relleno, en minúsculas
    // (como lo guarda MemberPayerAlias.Text). Vacío si no queda nada.
    public static string AliasText(string movement, string details)
    {
        var tokens = SignificantTokens(movement + " " + details);
        return string.Join(" ", tokens).ToLowerInvariant();
    }

    // Si vale la pena aprender el texto como alias: al menos dos palabras
    // significativas y al menos una que no sea jerga del banco (no se
    // aprenden "transferencia" ni apellidos sueltos como "vila").
    public static bool IsWorthLearning(string movement, string details)
    {
        var tokens = SignificantTokens(movement + " " + details);
        return tokens.Count >= 2 && tokens.Any(t => !MovementWords.Contains(t));
    }

    // Distancia de edición (Levenshtein) con tope: si supera max, devuelve
    // más que max sin seguir calculando. Implementada a mano para no añadir
    // paquetes (solo están aprobados los de la fila de dependencias).
    public static int EditDistanceCapped(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max)
        {
            return max + 1;
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            var rowMin = current[0];
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                rowMin = Math.Min(rowMin, current[j]);
            }

            if (rowMin > max)
            {
                return max + 1;
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
