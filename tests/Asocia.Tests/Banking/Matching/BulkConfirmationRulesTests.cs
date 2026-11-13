using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;

namespace Asocia.Tests.Banking.Matching;

// Punto 1 de la revisión: la masiva solo confirma si la mejor sugerencia
// supera a la segunda en BulkMinMargin, y nunca con identidad solo difusa.
// Función pura, sin base de datos.
public sealed class BulkConfirmationRulesTests
{
    private static readonly MatchingWeights Weights = new();

    private static PaymentSuggestion Suggestion(
        int memberId, double score, bool alias = false, bool fuzzyOnly = false)
    {
        IReadOnlyList<MatchReason> reasons = alias
            ? [MatchReason.NameMatch, MatchReason.AliasMatch, MatchReason.AmountMatchesCharge]
            : [MatchReason.NameMatch, MatchReason.AmountMatchesCharge];
        return new PaymentSuggestion(memberId, [1], score, reasons, fuzzyOnly);
    }

    [Fact]
    public void ClearGap_IsDecisive()
    {
        Assert.True(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0), Suggestion(2, 0.7), Weights));
    }

    [Fact]
    public void TieWithoutAlias_IsNotDecisive()
    {
        Assert.False(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0), Suggestion(2, 1.0), Weights));
    }

    [Fact]
    public void SmallGapWithoutAlias_IsNotDecisive()
    {
        Assert.False(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 0.95), Suggestion(2, 0.9), Weights));
    }

    [Fact]
    public void TieWithAliasForBest_IsDecisive()
    {
        Assert.True(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0, alias: true), Suggestion(2, 1.0), Weights));
    }

    [Fact]
    public void TieWithAliasForBoth_IsNotDecisive()
    {
        Assert.False(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0, alias: true), Suggestion(2, 1.0, alias: true), Weights));
    }

    [Fact]
    public void NoSecondCandidate_IsDecisive()
    {
        Assert.True(BulkConfirmationRules.IsDecisive(Suggestion(1, 0.5), null, Weights));
    }

    [Fact]
    public void FuzzyOnly_IsNeverDecisive()
    {
        Assert.False(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0, fuzzyOnly: true), null, Weights));
        Assert.False(BulkConfirmationRules.IsDecisive(
            Suggestion(1, 1.0, alias: false, fuzzyOnly: true), Suggestion(2, 0.3), Weights));
    }

    // Dos homónimas: el emparejador las empata a 1,0 y desempata por alias
    // (la primera es la que tiene el alias aprendido). Sin alias para
    // ninguna, el empate no decide y la masiva no confirma.
    [Fact]
    public void Homonyms_TieAtOne_AliasBreaksTheTie_AndDecidesBulk()
    {
        var matcher = new PaymentMatcher(Weights);
        var both = new List<PaymentCandidate>
        {
            Candidate(1, 5, "Marta", "Puig Soler", aliases: []),
            Candidate(2, 6, "Marta", "Puig Soler", aliases: ["marta puig soler"]),
        };
        var tx = new BankTransaction
        {
            Movement = "TRANSF AL SEU FAVOR",
            Details = "MARTA PUIG SOLER",
            Amount = 60,
            BookingDate = new DateOnly(2027, 2, 20),
            ValueDate = new DateOnly(2027, 2, 20),
        };

        var suggestions = matcher.Suggest(tx, both);

        Assert.Equal(2, suggestions.Count);
        Assert.Equal(1.0, suggestions[0].Score);
        Assert.Equal(1.0, suggestions[1].Score);
        Assert.Equal(2, suggestions[0].MemberId);
        Assert.True(BulkConfirmationRules.IsDecisive(suggestions[0], suggestions[1], Weights));
    }

    [Fact]
    public void Homonyms_WithoutAlias_TieDoesNotDecide()
    {
        var matcher = new PaymentMatcher(Weights);
        var both = new List<PaymentCandidate>
        {
            Candidate(1, 5, "Marta", "Puig Soler", aliases: []),
            Candidate(2, 6, "Marta", "Puig Soler", aliases: []),
        };
        var tx = new BankTransaction
        {
            Movement = "TRANSF AL SEU FAVOR",
            Details = "MARTA PUIG SOLER",
            Amount = 60,
            BookingDate = new DateOnly(2027, 2, 20),
            ValueDate = new DateOnly(2027, 2, 20),
        };

        var suggestions = matcher.Suggest(tx, both);

        Assert.Equal(2, suggestions.Count);
        Assert.False(BulkConfirmationRules.IsDecisive(suggestions[0], suggestions[1], Weights));
    }

    private static PaymentCandidate Candidate(
        int memberId, int number, string first, string last, string[] aliases) => new(
        memberId, number, first, last, aliases,
        [new CandidateCharge(10 + memberId, "Cuota anual 2027", 60, new DateOnly(2027, 3, 31))]);
}
