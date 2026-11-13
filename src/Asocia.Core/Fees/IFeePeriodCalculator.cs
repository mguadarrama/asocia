namespace Asocia.Core.Fees;

// Un periodo de cuota dentro de un año: inicio y fin incluidos.
public sealed record FeePeriodRange(DateOnly Start, DateOnly End);

// Calcula en que periodos se divide un año segun la periodicidad.
// La tarea 021 lo usa para generar las deudas de las cuotas periodicas.
public interface IFeePeriodCalculator
{
    IReadOnlyList<FeePeriodRange> GetPeriods(FeePeriod period, int year);
}

public sealed class FeePeriodCalculator : IFeePeriodCalculator
{
    public IReadOnlyList<FeePeriodRange> GetPeriods(FeePeriod period, int year)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);

        return period switch
        {
            FeePeriod.Annual => [FullYear(year)],
            FeePeriod.Semiannual =>
            [
                new FeePeriodRange(new DateOnly(year, 1, 1), new DateOnly(year, 6, 30)),
                new FeePeriodRange(new DateOnly(year, 7, 1), new DateOnly(year, 12, 31)),
            ],
            FeePeriod.Quarterly =>
            [
                new FeePeriodRange(new DateOnly(year, 1, 1), new DateOnly(year, 3, 31)),
                new FeePeriodRange(new DateOnly(year, 4, 1), new DateOnly(year, 6, 30)),
                new FeePeriodRange(new DateOnly(year, 7, 1), new DateOnly(year, 9, 30)),
                new FeePeriodRange(new DateOnly(year, 10, 1), new DateOnly(year, 12, 31)),
            ],
            FeePeriod.Monthly => MonthlyRanges(year),
            FeePeriod.None => [],
            _ => throw new ArgumentOutOfRangeException(nameof(period)),
        };
    }

    private static FeePeriodRange FullYear(int year) =>
        new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    private static IReadOnlyList<FeePeriodRange> MonthlyRanges(int year)
    {
        var ranges = new List<FeePeriodRange>(capacity: 12);
        for (var month = 1; month <= 12; month++)
        {
            ranges.Add(
                new FeePeriodRange(
                    new DateOnly(year, month, 1),
                    new DateOnly(year, month, DateTime.DaysInMonth(year, month))));
        }

        return ranges;
    }
}
