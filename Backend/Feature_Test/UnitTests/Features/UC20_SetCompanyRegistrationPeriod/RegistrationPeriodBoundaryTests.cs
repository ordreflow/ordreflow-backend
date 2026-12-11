using Domain.Aggregate;
using Domain.ValueObjects;

namespace Feature_Test.UnitTests.Features.UC20_SetCompanyRegistrationPeriod;

// UC-20 (FR-25, OTH-01): open work dates on boundary days, across month and year changes.
public sealed class RegistrationPeriodBoundaryTests
{
    private static readonly EmployeeId Admin = EmployeeId.Create(Guid.NewGuid()).Value;

    private static (DateOnly From, DateOnly Through) Open(RegistrationInterval interval, int? cutoff, string today)
    {
        var period = RegistrationPeriodMode.Create(Admin, interval, cutoff).Value.GetPermittedWorkDates(DateOnly.Parse(today)).Value;
        return (period.From.Value, period.Through.Value);
    }

    [Theory]
    [InlineData("2026-12-28", "2026-12-28", "2027-01-03")] // Monday of a week that crosses the year change
    [InlineData("2027-01-03", "2026-12-28", "2027-01-03")] // its Sunday, the last open day
    [InlineData("2027-01-04", "2027-01-04", "2027-01-10")] // the next Monday: the previous week is locked
    [InlineData("2026-03-01", "2026-02-23", "2026-03-01")] // Sunday 1 March: the week started in February
    public void Weekly_periods_run_monday_to_sunday_across_months_and_years(string today, string from, string through) =>
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(through)), Open(RegistrationInterval.Weekly, null, today));

    [Theory]
    [InlineData("2028-02-29", "2028-02-01", "2028-02-29")] // leap year
    [InlineData("2027-02-28", "2027-02-01", "2027-02-28")]
    [InlineData("2026-12-31", "2026-12-01", "2026-12-31")]
    [InlineData("2027-01-01", "2027-01-01", "2027-01-31")] // the day after: December is locked
    public void Monthly_periods_follow_the_calendar_month(string today, string from, string through) =>
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(through)), Open(RegistrationInterval.Monthy, null, today));

    [Theory]
    [InlineData(28, "2027-02-28", "2027-01-29", "2027-02-28")] // cutoff on the last day of February
    [InlineData(28, "2027-03-01", "2027-03-01", "2027-03-28")] // the day after the February cutoff
    [InlineData(28, "2026-12-29", "2026-12-29", "2027-01-28")] // crosses the year change
    [InlineData(1, "2026-12-01", "2026-11-02", "2026-12-01")] // cutoff day 1, on the cutoff
    [InlineData(1, "2026-12-02", "2026-12-02", "2027-01-01")] // cutoff day 1, the day after
    public void Custom_monthly_periods_end_on_the_cutoff_day(int cutoff, string today, string from, string through) =>
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(through)), Open(RegistrationInterval.DayInMonth, cutoff, today));

    [Theory]
    [InlineData("2026-12-31")]
    [InlineData("2027-01-01")]
    public void Daily_period_only_opens_today(string today) =>
        Assert.Equal((DateOnly.Parse(today), DateOnly.Parse(today)), Open(RegistrationInterval.Daily, null, today));
}
