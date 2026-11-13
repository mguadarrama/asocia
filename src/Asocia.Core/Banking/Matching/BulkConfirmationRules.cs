namespace Asocia.Core.Banking.Matching;

// Cuándo una sugerencia se puede confirmar sin que elija el tesorero (la
// confirmación masiva) y cuándo la fila es ambigua (la página avisa).
// La misma regla en los dos sitios: si la página no avisara de lo que el
// lote no confirma, el tesorero no sabría qué mirar a mano.
public static class BulkConfirmationRules
{
    // La mejor sugerencia decide por sí sola si: no se basa solo en
    // erratas, y supera a la segunda por BulkMinMargin o la supera con un
    // alias aprendido (conocimiento verificado por el tesorero, no una
    // conjetura: dos homónimas empatadas no se confirman solas, pero con
    // un alias para una de ellas sí).
    public static bool IsDecisive(
        PaymentSuggestion best,
        PaymentSuggestion? second,
        MatchingWeights weights)
    {
        ArgumentNullException.ThrowIfNull(best);
        ArgumentNullException.ThrowIfNull(weights);

        if (best.FuzzyNameOnly)
        {
            return false;
        }

        if (second is null)
        {
            return true;
        }

        if (best.Score - second.Score >= weights.BulkMinMargin)
        {
            return true;
        }

        return best.Reasons.Contains(MatchReason.AliasMatch)
            && !second.Reasons.Contains(MatchReason.AliasMatch);
    }
}
