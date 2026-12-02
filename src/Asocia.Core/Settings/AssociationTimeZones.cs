namespace Asocia.Core.Settings;

// Zonas horarias que ofrece el desplegable de ajustes y que el servicio
// acepta. Europe/Madrid siempre es elegible y sale la primera, aunque el
// sistema (por ejemplo Windows) no la traiga con ese identificador.
public static class AssociationTimeZones
{
    public const string Pinned = "Europe/Madrid";

    public static IReadOnlyList<TimeZoneOption> List()
    {
        var zones = TimeZoneInfo.GetSystemTimeZones();
        var list = new List<TimeZoneOption>(zones.Count + 1)
        {
            zones.FirstOrDefault(z => z.Id == Pinned) is { } madrid
                ? new TimeZoneOption(madrid.Id, madrid.DisplayName)
                : new TimeZoneOption(Pinned, Pinned),
        };

        foreach (var zone in zones)
        {
            if (zone.Id != Pinned)
            {
                list.Add(new TimeZoneOption(zone.Id, zone.DisplayName));
            }
        }

        return list;
    }

    public static bool Contains(string? id) =>
        id is not null && List().Any(z => string.Equals(z.Id, id, StringComparison.Ordinal));
}
