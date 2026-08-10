using Billing.Domain;

namespace RevenueReport.Tests;

/// <summary>--period must accept any quarter or fiscal year, and reject nonsense loudly.</summary>
public class PeriodTests
{
    [Fact]
    public void Quarter_spans_three_months_half_open()
    {
        Period q = Period.Parse("q3-2026");
        Assert.Equal(new DateOnly(2026, 7, 1), q.Start);
        Assert.Equal(new DateOnly(2026, 10, 1), q.EndExclusive); // exclusive
        Assert.Equal(new DateOnly(2026, 9, 30), q.LastDay);
        Assert.Equal("Q3 2026", q.Label);
    }

    [Fact]
    public void Fiscal_year_spans_the_calendar_year()
    {
        Period fy = Period.Parse("fy-2027");
        Assert.Equal(new DateOnly(2027, 1, 1), fy.Start);
        Assert.Equal(new DateOnly(2028, 1, 1), fy.EndExclusive);
        Assert.Equal("FY 2027", fy.Label);
    }

    [Theory]
    [InlineData("q1-2030", 1)]
    [InlineData("q4-2025", 10)]
    public void Any_quarter_is_accepted(string spec, int expectedStartMonth)
    {
        Assert.Equal(expectedStartMonth, Period.Parse(spec).Start.Month);
    }

    [Fact]
    public void Case_is_ignored()
    {
        Assert.Equal("Q2 2026", Period.Parse("Q2-2026").Label);
    }

    [Theory]
    [InlineData("q5-2026")]  // no 5th quarter
    [InlineData("q0-2026")]
    [InlineData("2026")]     // missing kind
    [InlineData("fy-nope")]  // bad year
    [InlineData("xy-2026")]  // unknown kind
    public void Malformed_periods_are_rejected(string spec)
    {
        Assert.Throws<FormatException>(() => Period.Parse(spec));
    }

    [Fact]
    public void Contains_is_inclusive_of_start_and_exclusive_of_end()
    {
        Period q = Period.Parse("q3-2026");
        Assert.True(q.Contains(new DateOnly(2026, 7, 1)));   // first day
        Assert.True(q.Contains(new DateOnly(2026, 9, 30)));  // last day
        Assert.False(q.Contains(new DateOnly(2026, 10, 1))); // first day of Q4
        Assert.False(q.Contains(new DateOnly(2026, 6, 30))); // last day of Q2
    }
}
