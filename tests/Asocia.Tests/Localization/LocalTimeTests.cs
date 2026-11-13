using Asocia.Core.Settings;
using Asocia.Web.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Localization;

// La hora de la asociación: Europe/Madrid por defecto. Un instante de las
// 23:30 UTC del 31 de diciembre se muestra como el 1 de enero.
public sealed class LocalTimeTests
{
    [Fact]
    public void ToLocal_NewYearsEve2330Utc_IsJanuaryFirstInMadrid()
    {
        var clock = new LocalTime(Options("Europe/Madrid"), NullLogger<LocalTime>.Instance);

        var local = clock.ToLocal(new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc));

        Assert.Equal(new DateOnly(2025, 1, 1), DateOnly.FromDateTime(local));
        Assert.Equal(new TimeOnly(0, 30), TimeOnly.FromDateTime(local));
    }

    [Fact]
    public void ToLocal_InvalidTimeZone_FallsBackToUtc()
    {
        var clock = new LocalTime(Options("No/Existe"), NullLogger<LocalTime>.Instance);

        var utc = new DateTime(2024, 12, 31, 23, 30, 0, DateTimeKind.Utc);
        var local = clock.ToLocal(utc);

        Assert.Equal(utc, DateTime.SpecifyKind(local, DateTimeKind.Utc));
    }

    private static IOptionsMonitor<AsociaOptions> Options(string timeZone) =>
        new StubOptionsMonitor(new AsociaOptions { TimeZone = timeZone });

    private sealed class StubOptionsMonitor(AsociaOptions value) : IOptionsMonitor<AsociaOptions>
    {
        public AsociaOptions CurrentValue => value;

        public AsociaOptions Get(string? name) => value;

        public IDisposable OnChange(Action<AsociaOptions, string?> listener) => NullDisposable.Instance;

        private sealed class NullDisposable : IDisposable
        {
            public static readonly NullDisposable Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
