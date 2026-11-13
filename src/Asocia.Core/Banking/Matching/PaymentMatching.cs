namespace Asocia.Core.Banking.Matching;

// Una deuda pendiente de un socio, candidata a cobrarse con un movimiento.
// Van ordenadas de más antigua a más reciente (vencimiento y luego id).
public sealed record CandidateCharge(int ChargeId, string Concept, decimal PendingAmount, DateOnly DueDate);

// Un socio activo con sus alias aprendidos y sus deudas pendientes.
public sealed record PaymentCandidate(
    int MemberId,
    int MemberNumber,
    string FirstName,
    string LastName,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<CandidateCharge> PendingCharges);

// Una propuesta del emparejador: como mucho 3 por movimiento, ordenadas
// por puntuación. Solo propone: nunca asigna sola, ni con puntuación 1.
// FuzzyNameOnly marca que el nombre solo coincide por erratas (distancia 1)
// sin alias ni número de socio: sirve para no confirmar en masa.
public sealed record PaymentSuggestion(
    int MemberId,
    IReadOnlyList<int> FeeChargeIds,
    double Score,
    IReadOnlyList<MatchReason> Reasons,
    bool FuzzyNameOnly = false);
