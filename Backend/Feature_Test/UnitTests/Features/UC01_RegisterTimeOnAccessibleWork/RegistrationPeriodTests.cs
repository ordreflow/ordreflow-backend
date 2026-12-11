using Domain.Aggregate;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC01_RegisterTimeOnAccessibleWork;

// UC-01: the permitted registration period decides which work dates an employee may register on.
public sealed class RegistrationPeriodTests
{
    private static RegistrationPeriodMode Mode(RegistrationInterval interval, int? day = null) =>
        RegistrationPeriodMode.Create(NewEmployeeId(), interval, day).Value;

    [Fact]
    public void Daily_period_only_permits_today()
    {
        var period = Mode(RegistrationInterval.Daily).GetPermittedWorkDates(Today).Value;

        Assert.Equal(Today, period.From.Value);
        Assert.Equal(Today, period.Through.Value);
    }

    [Fact]
    public void Weekly_period_runs_from_monday_through_sunday()
    {
        var wednesday = new DateOnly(2026, 10, 7);

        var period = Mode(RegistrationInterval.Weekly).GetPermittedWorkDates(wednesday).Value;

        Assert.Equal(new DateOnly(2026, 10, 5), period.From.Value);
        Assert.Equal(new DateOnly(2026, 10, 11), period.Through.Value);
    }

    [Fact]
    public void Monthly_period_covers_the_calendar_month()
    {
        var period = Mode(RegistrationInterval.Monthy).GetPermittedWorkDates(new DateOnly(2026, 2, 10)).Value;

        Assert.Equal(new DateOnly(2026, 2, 1), period.From.Value);
        Assert.Equal(new DateOnly(2026, 2, 28), period.Through.Value);
    }

    [Theory]
    [InlineData(10, 9, 19, 10, 18)] // before the cutoff: the period ends on this month's 18th
    [InlineData(18, 9, 19, 10, 18)] // on the cutoff day itself
    [InlineData(20, 10, 19, 11, 18)] // after the cutoff: the next period has started
    public void Day_in_month_period_runs_from_the_day_after_the_cutoff(int day, int fromMonth, int fromDay, int toMonth, int toDay)
    {
        var period = Mode(RegistrationInterval.DayInMonth, 18).GetPermittedWorkDates(new DateOnly(2026, 10, day)).Value;

        Assert.Equal(new DateOnly(2026, fromMonth, fromDay), period.From.Value);
        Assert.Equal(new DateOnly(2026, toMonth, toDay), period.Through.Value);
    }

    [Theory]
    [InlineData(RegistrationInterval.DayInMonth, null)]
    [InlineData(RegistrationInterval.DayInMonth, 29)]
    [InlineData(RegistrationInterval.DayInMonth, 0)]
    [InlineData(RegistrationInterval.Weekly, 10)]
    public void Cutoff_day_is_required_and_only_valid_for_a_custom_monthly_period(RegistrationInterval interval, int? day)
    {
        var result = RegistrationPeriodMode.Create(NewEmployeeId(), interval, day);

        Assert.Equal("InvalidDayInMonth", Code(result));
    }

    [Fact]
    public void Period_mode_requires_an_administrator()
    {
        Assert.Equal("AdminRequired", Code(RegistrationPeriodMode.Create(null!, RegistrationInterval.Weekly, null)));
    }
}
