namespace Asocia.Core.Members;

// Plazo de conservación de los datos de un exsocio. Es la misma regla que
// usa PrivacyCandidates para proponer candidatos: hay que dar de baja antes
// de «hoy menos los años configurados». Sin plazo (null o <= 0) nadie lo ha
// superado, así que para anonimizar antes de tiempo hace falta la marca de
// petición del exsocio (derecho de supresión).
public static class MemberRetention
{
    public static DateOnly Cutoff(DateOnly today, int years) => today.AddYears(-years);

    public static bool HasElapsed(DateOnly? leftOn, DateOnly today, int? years) =>
        years is > 0
        && leftOn is { } left
        && left < Cutoff(today, years.Value);
}
