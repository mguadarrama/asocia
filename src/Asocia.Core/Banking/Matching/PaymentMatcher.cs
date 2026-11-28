namespace Asocia.Core.Banking.Matching;

// Compara el texto del movimiento (Moviment y Més dades juntos: el nombre
// del ordenante puede estar en cualquiera de las dos columnas) con cada
// candidato y propone como mucho las 3 mejores coincidencias.
public sealed class PaymentMatcher(MatchingWeights weights) : IPaymentMatcher
{
    private readonly MatchingWeights _weights = weights;

    public IReadOnlyList<PaymentSuggestion> Suggest(
        BankTransaction transaction,
        IReadOnlyList<PaymentCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(candidates);

        var text = transaction.Movement + " " + transaction.Details;
        var tokens = PayerTextNormalizer.Tokenize(text);
        var tokenSet = new HashSet<string>(tokens, StringComparer.Ordinal);
        var significant = PayerTextNormalizer.SignificantTokens(text);
        var numberedMembers = NumberedMembers(significant);

        // Solo los tokens de 5 o más letras pueden coincidir por errata
        // (lo exige TokenMatches): se filtran una vez por movimiento en
        // lugar de hacerlo por cada socio.
        var longTokens = tokens.Where(t => t.Length >= 5).ToList();

        var suggestions = new List<PaymentSuggestion>();
        foreach (var candidate in candidates)
        {
            var suggestion = SuggestFor(transaction.Amount, candidate, tokenSet, longTokens, significant, numberedMembers);
            if (suggestion is not null)
            {
                suggestions.Add(suggestion);
            }
        }

        return suggestions
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.Reasons.Contains(MatchReason.AliasMatch))
            .ThenBy(s => s.MemberId)
            .Take(_weights.MaxSuggestions)
            .ToList();
    }

    private PaymentSuggestion? SuggestFor(
        decimal amount,
        PaymentCandidate candidate,
        HashSet<string> tokenSet,
        IReadOnlyList<string> longTokens,
        IReadOnlyList<string> significant,
        HashSet<int> numberedMembers)
    {
        if (candidate.PendingCharges.Count == 0)
        {
            return null;
        }

        // Los candidatos ya vienen ordenados por vencimiento e id: solo se
        // ordena si llega desordenado. El resultado es el mismo.
        var ordered = IsOrdered(candidate.PendingCharges)
            ? candidate.PendingCharges
            : candidate.PendingCharges.OrderBy(c => c.DueDate).ThenBy(c => c.ChargeId).ToList();

        var reasons = new List<MatchReason>();
        double identity = 0;

        var (nameScore, exactHits) = NameScore(candidate, tokenSet, longTokens);
        if (nameScore >= _weights.NameThreshold)
        {
            reasons.Add(MatchReason.NameMatch);
            identity = Math.Max(identity, nameScore * _weights.Name);
        }

        var aliasMatch = candidate.Aliases.Any(a => AliasMatches(a, significant));
        if (aliasMatch)
        {
            reasons.Add(MatchReason.AliasMatch);
            identity = Math.Max(identity, _weights.Alias);
        }

        var numberMatch = numberedMembers.Contains(candidate.MemberNumber);
        if (numberMatch)
        {
            reasons.Add(MatchReason.MemberNumberInText);
            identity += _weights.MemberNumber;
        }

        // Sin nombre, alias ni número, coincidir en el importe no significa
        // nada (casi todas las cuotas son iguales): no se sugiere.
        if (identity <= 0)
        {
            return null;
        }

        var (chargeIds, amountBonus, amountReason) = MatchAmount(amount, ordered);
        if (amountReason is not null)
        {
            reasons.Add(amountReason.Value);
            identity += amountBonus;
        }

        var score = Math.Min(1, identity);
        if (score < _weights.MinScore)
        {
            return null;
        }

        // Solo erratas y sin alias ni número: la identidad es débil aunque
        // la puntuación llegue al mínimo (BulkConfirmationRules la veta).
        var fuzzyOnly = reasons.Contains(MatchReason.NameMatch)
            && !aliasMatch
            && !numberMatch
            && exactHits == 0;
        return new PaymentSuggestion(candidate.MemberId, chargeIds, score, reasons, fuzzyOnly);
    }

    // Comprueba el orden de vencimiento e id sin ordenar: O(n) con salida
    // temprana, frente al O(n log n) con reservas de OrderBy.
    private static bool IsOrdered(IReadOnlyList<CandidateCharge> charges)
    {
        for (var i = 1; i < charges.Count; i++)
        {
            var previous = charges[i - 1];
            var current = charges[i];
            if (previous.DueDate > current.DueDate
                || (previous.DueDate == current.DueDate && previous.ChargeId > current.ChargeId))
            {
                return false;
            }
        }

        return true;
    }

    // Parte del nombre y los apellidos que aparece en el texto. El nombre
    // de pila pesa casi la mitad: dos socios con los mismos apellidos no
    // empatan si el nombre solo coincide con uno. Se acepta una errata
    // (distancia 1) en tokens de 5 o más letras.
    private (double Score, int ExactHits) NameScore(
        PaymentCandidate candidate, HashSet<string> tokenSet, IReadOnlyList<string> longTokens)
    {
        var first = PayerTextNormalizer.Tokenize(candidate.FirstName);
        var last = PayerTextNormalizer.Tokenize(candidate.LastName);
        var (firstFrac, firstExact) = FractionFound(first, tokenSet, longTokens);
        var (lastFrac, lastExact) = FractionFound(last, tokenSet, longTokens);
        var score = _weights.FirstNameShare * firstFrac + (1 - _weights.FirstNameShare) * lastFrac;
        return (score, firstExact + lastExact);
    }

    private static (double Fraction, int Exact) FractionFound(
        IReadOnlyList<string> wanted, HashSet<string> tokenSet, IReadOnlyList<string> longTokens)
    {
        if (wanted.Count == 0)
        {
            return (1, 0);
        }

        var exact = wanted.Count(tokenSet.Contains);
        var found = exact + wanted.Count(t => !tokenSet.Contains(t) && TokenMatches(t, longTokens));
        return ((double)found / wanted.Count, exact);
    }

    private static bool TokenMatches(string wanted, IReadOnlyList<string> longTokens)
    {
        if (wanted.Length < 5)
        {
            return false;
        }

        return longTokens.Any(t => PayerTextNormalizer.EditDistanceCapped(wanted, t, 1) <= 1);
    }

    // El alias tiene que aparecer entero y seguido en el texto.
    private static bool AliasMatches(string alias, IReadOnlyList<string> significant)
    {
        var wanted = PayerTextNormalizer.Tokenize(alias);
        if (wanted.Count == 0 || wanted.Count > significant.Count)
        {
            return false;
        }

        for (var start = 0; start <= significant.Count - wanted.Count; start++)
        {
            var matches = true;
            for (var i = 0; i < wanted.Count; i++)
            {
                if (!string.Equals(significant[start + i], wanted[i], StringComparison.Ordinal))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    private (IReadOnlyList<int> ChargeIds, double Bonus, MatchReason? Reason) MatchAmount(
        decimal amount,
        IReadOnlyList<CandidateCharge> ordered)
    {
        var single = ordered.FirstOrDefault(c => c.PendingAmount == amount);
        if (single is not null)
        {
            return ([single.ChargeId], _weights.AmountSingle, MatchReason.AmountMatchesCharge);
        }

        var prefix = new List<int>();
        var sum = 0m;
        foreach (var charge in ordered)
        {
            sum += charge.PendingAmount;
            prefix.Add(charge.ChargeId);
            if (sum == amount && prefix.Count > 1)
            {
                return (prefix, _weights.AmountSum, MatchReason.AmountMatchesSumOfCharges);
            }

            if (sum >= amount)
            {
                break;
            }
        }

        return ([ordered[0].ChargeId], 0, null);
    }

    // Números citados como "SOCI 12", "SOCIO 12", "SÒCIA 12" o "NUM 12":
    // la palabra clave va seguida del número. Sin regex: los tokens ya
    // vienen normalizados y partidos.
    private static readonly HashSet<string> NumberKeywords = new(StringComparer.Ordinal)
    {
        "SOCI", "SOCIO", "SOCIA", "SOCIS", "SOCIES", "NUMERO", "NUM", "N",
    };

    private static HashSet<int> NumberedMembers(IReadOnlyList<string> significant)
    {
        var result = new HashSet<int>();
        for (var i = 0; i + 1 < significant.Count; i++)
        {
            if (!NumberKeywords.Contains(significant[i]))
            {
                continue;
            }

            var digits = significant[i + 1];
            if (digits.Length is >= 1 and <= 6
                && digits.All(char.IsDigit)
                && int.TryParse(digits, out var number))
            {
                result.Add(number);
            }
        }

        return result;
    }
}
