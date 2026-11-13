using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;

namespace Asocia.Tests.Banking.Matching;

// El emparejador es una función pura: movimiento + candidatos en memoria,
// sin base de datos. Criterios 1 a 6 de la tarea 032.
public sealed class PaymentMatcherTests
{
    private static readonly MatchingWeights Weights = new();
    private static readonly PaymentMatcher Matcher = new(Weights);

    // Criterio 1: nombre en Details + importe igual a la deuda.
    [Fact]
    public void KnownPayerText_SuggestsMemberWithNameAndAmountReasons()
    {
        var marta = Candidate(memberId: 1, number: 5, "Marta", "Puig Soler", chargeId: 11, pending: 60);
        var other = Candidate(memberId: 2, number: 6, "Anna", "Ferrer Ribas", chargeId: 12, pending: 60);

        var best = Suggest("TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60, marta, other);

        Assert.Equal(1, best.MemberId);
        Assert.Equal([11], best.FeeChargeIds);
        Assert.True(best.Score >= 0.9, $"Puntuación {best.Score} menor que 0,9.");
        Assert.Contains(MatchReason.NameMatch, best.Reasons);
        Assert.Contains(MatchReason.AmountMatchesCharge, best.Reasons);
    }

    // Criterio 2: el nombre en Moviment da la misma sugerencia.
    [Fact]
    public void NameInMovementColumn_SuggestsTheSame()
    {
        var marta = Candidate(memberId: 1, number: 5, "Marta", "Puig Soler", chargeId: 11, pending: 60);

        var fromDetails = Suggest("TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60, marta);
        var fromMovement = Suggest("MARTA PUIG SOLER", "QUOTA 2027", 60, marta);

        Assert.Equal(fromDetails.MemberId, fromMovement.MemberId);
        Assert.Equal(fromDetails.FeeChargeIds, fromMovement.FeeChargeIds);
        Assert.Equal(fromDetails.Reasons, fromMovement.Reasons);
        Assert.True(fromMovement.Score >= 0.9, $"Puntuación {fromMovement.Score} menor que 0,9.");
    }

    // Criterio 3: "QUOTA 2027 SOCI 12" propone al socio número 12.
    [Fact]
    public void MemberNumberInText_SuggestsThatMember()
    {
        var twelve = Candidate(memberId: 1, number: 12, "Quim", "Roig Valls", chargeId: 11, pending: 60);
        var other = Candidate(memberId: 2, number: 34, "Laia", "Font Casals", chargeId: 12, pending: 60);

        var best = Suggest("TRASPAS", "QUOTA 2027 SOCI 12", 60, twelve, other);

        Assert.Equal(1, best.MemberId);
        Assert.Contains(MatchReason.MemberNumberInText, best.Reasons);
    }

    // Criterio 4: una errata (distancia 1 en token de 5+ letras) sigue
    // proponiendo a la socia.
    [Fact]
    public void TypoInLastName_StillSuggestsMember()
    {
        var marta = Candidate(memberId: 1, number: 5, "Marta", "Puig Soler", chargeId: 11, pending: 60);
        var other = Candidate(memberId: 2, number: 6, "Anna", "Ferrer Ribas", chargeId: 12, pending: 60);

        var best = Suggest("TRANSF AL SEU FAVOR", "MARTA PUIK SOLER", 60, marta, other);

        Assert.Equal(1, best.MemberId);
        Assert.Contains(MatchReason.NameMatch, best.Reasons);
    }

    // Criterio 5: dos socias con los mismos apellidos no empatan si el
    // nombre de pila solo coincide con una.
    [Fact]
    public void SameLastNames_DoesNotTie_WhenFirstNameMatchesOne()
    {
        var marta = Candidate(memberId: 1, number: 5, "Marta", "Puig Soler", chargeId: 11, pending: 60);
        var anna = Candidate(memberId: 2, number: 6, "Anna", "Puig Soler", chargeId: 12, pending: 60);

        var suggestions = Matcher.Suggest(Transaction("TRANSF", "MARTA PUIG SOLER", 60), [marta, anna]);

        Assert.Equal(1, suggestions[0].MemberId);
        Assert.True(
            suggestions.Count < 2 || suggestions[0].Score > suggestions[1].Score,
            "Las dos socias empatan: el nombre de pila no desempata.");
    }

    // Criterio 6: 120 € con dos deudas de 60 € propone las dos.
    [Fact]
    public void AmountMatchingSumOfCharges_SuggestsBothOldestFirst()
    {
        var member = new PaymentCandidate(
            1, 5, "Marta", "Puig Soler", [],
            [
                new CandidateCharge(11, "Cuota anual 2026", 60, new DateOnly(2026, 3, 31)),
                new CandidateCharge(12, "Cuota anual 2027", 60, new DateOnly(2027, 3, 31)),
            ]);

        var best = Suggest("TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 120, member);

        Assert.Equal([11, 12], best.FeeChargeIds);
        Assert.Contains(MatchReason.AmountMatchesSumOfCharges, best.Reasons);
        Assert.DoesNotContain(MatchReason.AmountMatchesCharge, best.Reasons);
    }

    [Fact]
    public void NoEvidence_SuggestsNobody()
    {
        var marta = Candidate(memberId: 1, number: 5, "Marta", "Puig Soler", chargeId: 11, pending: 60);

        var suggestions = Matcher.Suggest(Transaction("REBUT", "FACTURA AIGUA", 45.20m), [marta]);

        Assert.Empty(suggestions);
    }

    [Fact]
    public void AtMostThreeSuggestions_OrderedByScore()
    {
        var candidates = Enumerable.Range(1, 5)
            .Select(i => Candidate(memberId: i, number: 100 + i, "Marta", $"Puig Soler{i}", chargeId: 10 + i, pending: 60))
            .ToList();

        var suggestions = Matcher.Suggest(Transaction("TRANSF", "MARTA PUIG SOLER", 60), candidates);

        Assert.True(suggestions.Count <= 3, $"Demasiadas sugerencias: {suggestions.Count}.");
        Assert.Equal(suggestions.OrderByDescending(s => s.Score).Select(s => s.MemberId), suggestions.Select(s => s.MemberId));
    }

    private static PaymentSuggestion Suggest(
        string movement, string details, decimal amount, params PaymentCandidate[] candidates)
    {
        var suggestions = Matcher.Suggest(Transaction(movement, details, amount), candidates);
        Assert.NotEmpty(suggestions);
        return suggestions[0];
    }

    private static BankTransaction Transaction(string movement, string details, decimal amount) => new()
    {
        Movement = movement,
        Details = details,
        Amount = amount,
        BookingDate = new DateOnly(2027, 2, 20),
        ValueDate = new DateOnly(2027, 2, 20),
    };

    private static PaymentCandidate Candidate(
        int memberId, int number, string firstName, string lastName, int chargeId, decimal pending) => new(
        memberId, number, firstName, lastName, [],
        [new CandidateCharge(chargeId, "Cuota anual 2027", pending, new DateOnly(2027, 3, 31))]);
}
