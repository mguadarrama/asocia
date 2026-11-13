namespace Asocia.Core.Banking.Matching;

// Pesos del emparejador, con valores por defecto ajustados a mano.
// La puntuación final es la suma de la mejor prueba de identidad
// (alias o nombre, no las dos) más el número de socio y el importe,
// limitada a 1. Solo se sugiere a partir de MinScore.
//
// Por qué cada valor:
// - Alias (0,60): un alias aprendido ("JOAN VILA ROCA" pagando las cuotas
//   de Jordi) casi identifica solo; se reserva un margen porque el alias
//   lo escribió un tesorero y podría estar mal asignado.
// - Name (0,70): el nombre completo identifica mucho, pero hay homónimos
//   y apellidos comunes; por eso no llega a 1 sin el importe. El nombre
//   de pila pesa casi la mitad (FirstNameShare): dos socias que comparten
//   apellidos no empatan si el nombre de pila solo coincide con una.
// - MemberNumber (0,40): "SOCI 12" es una prueba fuerte, pero el texto lo
//   escribe el ordenante y puede citar a otro socio o ser casualidad.
// - AmountSingle (0,30) y AmountSum (0,25): el importe confirma, no
//   identifica (casi todas las cuotas son de 60 €); la suma de varias
//   deudas confirma un poco menos porque es más fácil acertar por azar.
//   El importe solo suma si ya hay alguna prueba de identidad: sin nombre,
//   alias ni número, coincidir en 60 € no significa nada.
// - NameThreshold (0,50): por debajo de media coincidencia de nombre
//   (por ejemplo, solo un apellido común) no hay motivo NameMatch.
// - MinScore (0,25): corta el ruido, pero deja pasar un número de socio
//   o un alias solos, que ya son pruebas suficientes para proponer.
// - MaxSuggestions (3): la página muestra la mejor y despliega las otras.
// - BulkMinMargin (0,15): en la confirmación masiva, la mejor sugerencia
//   tiene que superar a la segunda por este margen. Dos conjeturas iguales
//   (por ejemplo, dos homónimas con la misma puntuación) no se confirman
//   solas: sería elegir al azar. Un alias aprendido sí desempata
//   (BulkConfirmationRules): es conocimiento verificado por el tesorero,
//   no una conjetura.
public sealed class MatchingWeights
{
    public double Alias { get; init; } = 0.60;

    public double Name { get; init; } = 0.70;

    public double FirstNameShare { get; init; } = 0.45;

    public double MemberNumber { get; init; } = 0.40;

    public double AmountSingle { get; init; } = 0.30;

    public double AmountSum { get; init; } = 0.25;

    public double NameThreshold { get; init; } = 0.50;

    public double MinScore { get; init; } = 0.25;

    public int MaxSuggestions { get; init; } = 3;

    public double BulkMinMargin { get; init; } = 0.15;
}
