using Foundation.Application.Reports;
using Foundation.Domain;

namespace Foundation.Application.Tests;

public sealed class ReportPeriodTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");

    // 1h em UTC do dia 17 ainda é dia 16 no Brasil.
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Without_dates_it_is_the_last_thirty_days_in_the_company_zone()
    {
        var period = Create(null, null).Value;

        Assert.Equal((new DateOnly(2026, 9, 17), new DateOnly(2026, 10, 16)), (period.From, period.To));
        Assert.Equal(new DateTimeOffset(2026, 9, 17, 3, 0, 0, TimeSpan.Zero), period.Start);
        Assert.True(period.Contains(Now));
        Assert.False(period.Contains(period.End));
        Assert.Equal(new DateOnly(2026, 10, 16), period.BucketOf(Now));
        Assert.Equal(30, period.Buckets().Count);
    }

    [Fact]
    public void It_compares_with_the_days_before_or_with_the_same_dates_last_year()
    {
        var before = Create(new(2026, 10, 1), new(2026, 10, 10)).Value.Previous;
        Assert.Equal((new DateOnly(2026, 9, 21), new DateOnly(2026, 9, 30)), (before.From, before.To));

        var year = Create(new(2026, 10, 1), new(2026, 10, 10), ReportComparison.LastYear).Value.Previous;
        Assert.Equal((new DateOnly(2025, 10, 1), new DateOnly(2025, 10, 10)), (year.From, year.To));
    }

    [Fact]
    public void The_series_goes_by_day_week_or_month_and_keeps_the_empty_points()
    {
        var weeks = Create(new(2026, 7, 1), new(2026, 9, 30)).Value;
        Assert.Equal(ReportGranularity.Week, weeks.Granularity);
        Assert.Equal(new DateOnly(2026, 6, 29), weeks.Buckets()[0]);

        var months = Create(new(2026, 1, 15), new(2026, 12, 31)).Value;
        Assert.Equal(new ReportPeriodResponse(new(2026, 1, 15), new(2026, 12, 31), ReportGranularity.Month), months.ToResponse());
        Assert.Equal(12, months.Buckets().Count);
        Assert.Equal(new DateOnly(2026, 3, 1), months.BucketOf(new DateOnly(2026, 3, 20)));
    }

    [Theory]
    [InlineData("2026-10-01", null, "to")]
    [InlineData(null, "2026-10-01", "from")]
    [InlineData("2026-10-02", "2026-10-01", "to")]
    [InlineData("2024-01-01", "2026-10-01", "to")]
    public void Bad_dates_say_which_field_is_wrong(string? from, string? to, string field)
    {
        var result = Create(from is null ? null : DateOnly.Parse(from, null), to is null ? null : DateOnly.Parse(to, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal([field], result.Error.Details!.Keys);
    }

    [Fact]
    public void Without_a_base_there_is_no_ratio_and_the_median_ignores_the_outlier()
    {
        Assert.Null(ReportMath.Ratio(3, 0));
        Assert.Equal(0.25m, ReportMath.Ratio(1, 4));
        Assert.Null(ReportMath.Median([]));
        Assert.Equal(3m, ReportMath.Median([2, 400, 3]));
        Assert.Equal(2.5m, ReportMath.Median([3, 2]));
    }

    private static Result<ReportPeriod> Create(DateOnly? from, DateOnly? to, ReportComparison comparison = ReportComparison.PreviousPeriod) =>
        ReportPeriod.Create(from, to, comparison, Now, Zone);
}
