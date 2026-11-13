using Asocia.Core.Settings;
using Asocia.Web.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace Asocia.Tests.Localization;

// La hora de la asociación sale de AssociationSettings.TimeZoneId, el mismo
// ajuste que usa la cola de emails. Europe/Madrid por defecto: un instante
// de las 23:30 UTC del 31 de diciembre se muestra como el 1 de enero.
public sealed class LocalTimeTests
{
    [Fact]
    public void ToLocal_NewYearsEve2330Utc_IsJanuaryFirstInMadrid()
    {
        var clock = Create("Europe/Madrid");

        var local = clock.ToLocal(new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc));

        Assert.Equal(new DateOnly(2025, 1, 1), DateOnly.FromDateTime(local));
        Assert.Equal(new TimeOnly(0, 30), TimeOnly.FromDateTime(local));
    }

    [Fact]
    public void ToLocal_UtcTimeZone_KeepsDecemberThirtyFirst()
    {
        var clock = Create("UTC");

        var local = clock.ToLocal(new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc));

        Assert.Equal(new DateOnly(2024, 12, 31), DateOnly.FromDateTime(local));
        Assert.Equal(new TimeOnly(23, 30), TimeOnly.FromDateTime(local));
    }

    [Fact]
    public void ToLocal_InvalidTimeZone_FallsBackToUtc()
    {
        var clock = Create("No/Existe");

        var utc = new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc);
        var local = clock.ToLocal(utc);

        Assert.Equal(utc, DateTime.SpecifyKind(local, DateTimeKind.Utc));
    }

    // La zona se resuelve una vez por instancia (una por petición): al
    // cambiar el ajuste, la petición siguiente ya muestra la hora nueva.
    [Fact]
    public void ToLocal_PicksUpTimeZoneChange_OnNextRequest()
    {
        var settings = new StubSettings("Europe/Madrid");
        var before = new LocalTime(settings, NullLogger<LocalTime>.Instance);
        var instant = new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc);

        Assert.Equal(new DateOnly(2025, 1, 1), DateOnly.FromDateTime(before.ToLocal(instant)));

        settings.Current.TimeZoneId = "UTC";
        var after = new LocalTime(settings, NullLogger<LocalTime>.Instance);

        Assert.Equal(new DateOnly(2024, 12, 31), DateOnly.FromDateTime(after.ToLocal(instant)));
    }

    private static LocalTime Create(string timeZoneId) =>
        new(new StubSettings(timeZoneId), NullLogger<LocalTime>.Instance);

    private sealed class StubSettings(string timeZoneId) : IAssociationSettingsProvider
    {
        public AssociationSettings Current { get; } = new() { TimeZoneId = timeZoneId };

        public Task<AssociationSettings> GetAsync(CancellationToken ct = default) =>
            Task.FromResult(Current);

        public void Invalidate()
        {
        }
    }
}
