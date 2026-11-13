using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.Periods;

public sealed class FeePeriodCalculatorTests
{
    private readonly IFeePeriodCalculator _calculator = new FeePeriodCalculator();

    [Fact]
    public void Annual_ReturnsSingleFullYearPeriod()
    {
        var periods = _calculator.GetPeriods(FeePeriod.Annual, 2027);

        var single = Assert.Single(periods);
        Assert.Equal(new DateOnly(2027, 1, 1), single.Start);
        Assert.Equal(new DateOnly(2027, 12, 31), single.End);
    }

    [Fact]
    public void Semiannual_ReturnsTwoHalfYearPeriods()
    {
        var periods = _calculator.GetPeriods(FeePeriod.Semiannual, 2027);

        Assert.Equal(
            [
                new FeePeriodRange(new DateOnly(2027, 1, 1), new DateOnly(2027, 6, 30)),
                new FeePeriodRange(new DateOnly(2027, 7, 1), new DateOnly(2027, 12, 31)),
            ],
            periods);
    }

    [Fact]
    public void Quarterly_ReturnsFourQuarterPeriods()
    {
        var periods = _calculator.GetPeriods(FeePeriod.Quarterly, 2027);

        Assert.Equal(
            [
                new FeePeriodRange(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)),
                new FeePeriodRange(new DateOnly(2027, 4, 1), new DateOnly(2027, 6, 30)),
                new FeePeriodRange(new DateOnly(2027, 7, 1), new DateOnly(2027, 9, 30)),
                new FeePeriodRange(new DateOnly(2027, 10, 1), new DateOnly(2027, 12, 31)),
            ],
            periods);
    }

    [Fact]
    public void Monthly_ReturnsTwelveMonthPeriods()
    {
        var periods = _calculator.GetPeriods(FeePeriod.Monthly, 2027);

        Assert.Equal(12, periods.Count);
        Assert.Equal(new FeePeriodRange(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)), periods[0]);
        Assert.Equal(new FeePeriodRange(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)), periods[1]);
        Assert.Equal(new FeePeriodRange(new DateOnly(2027, 12, 1), new DateOnly(2027, 12, 31)), periods[11]);
    }

    [Fact]
    public void Monthly_InLeapYear_FebruaryHas29Days()
    {
        var periods = _calculator.GetPeriods(FeePeriod.Monthly, 2024);

        Assert.Equal(12, periods.Count);
        Assert.Equal(new FeePeriodRange(new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 29)), periods[1]);
    }

    [Fact]
    public void None_ReturnsNoPeriods()
    {
        Assert.Empty(_calculator.GetPeriods(FeePeriod.None, 2027));
    }

    [Fact]
    public void Periods_AreContiguousAndCoverTheWholeYear()
    {
        foreach (var period in new[] { FeePeriod.Annual, FeePeriod.Semiannual, FeePeriod.Quarterly, FeePeriod.Monthly })
        {
            var periods = _calculator.GetPeriods(period, 2027);

            Assert.Equal(new DateOnly(2027, 1, 1), periods[0].Start);
            Assert.Equal(new DateOnly(2027, 12, 31), periods[^1].End);
            for (var i = 1; i < periods.Count; i++)
            {
                Assert.Equal(periods[i - 1].End.AddDays(1), periods[i].Start);
            }
        }
    }
}
