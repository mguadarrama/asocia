namespace Asocia.Core.Banking.Matching;

// Por qué se propone un socio para un movimiento. Se muestran con textos
// de BankingText (Reason_*), nunca escritos a mano en la página.
public enum MatchReason
{
    // Algun token del nombre o los apellidos del socio aparece en el texto.
    NameMatch,

    // Un alias aprendido del socio aparece entero en el texto.
    AliasMatch,

    // El texto trae "SOCI 12", "SOCIO 12" o "NUM 12" con su número.
    MemberNumberInText,

    // El importe coincide con lo pendiente de una de sus deudas.
    AmountMatchesCharge,

    // El importe coincide con la suma de varias de sus deudas.
    AmountMatchesSumOfCharges,
}
