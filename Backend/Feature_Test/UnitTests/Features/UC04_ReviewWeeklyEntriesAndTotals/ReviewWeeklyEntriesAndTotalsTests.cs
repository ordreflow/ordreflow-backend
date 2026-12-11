using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC04_ReviewWeeklyEntriesAndTotals;

// UC-04: Review weekly entries and totals (#51)
public sealed class ReviewWeeklyEntriesAndTotalsTests
{
    [Fact]
    public void Week_contains_its_first_and_last_day_but_not_the_days_around_it()
    {
        var week = CurrentWeek;

        Assert.True(week.Contains(Date(Today)));
        Assert.True(week.Contains(Date(Today.AddDays(6))));
        Assert.False(week.Contains(Date(Today.AddDays(-1))));
        Assert.False(week.Contains(Date(Today.AddDays(7))));
    }

    [Fact]
    public void Period_cannot_end_before_it_starts()
    {
        var result = WorkDatePeriod.Create(Date(Today), Date(Today.AddDays(-1)));

        Assert.Equal("InvalidWorkDatePeriod", Code(result));
    }

    [Fact]
    public void Current_values_reflect_the_latest_version_while_history_is_kept()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner, hours: 2m);

        Assert.True(entry.Change(owner, Date(Today.AddDays(1)), Hours(3.5m), Text("Updated"), CurrentWeek, Now.AddMinutes(1)).IsSuccess);

        Assert.Equal(3.5m, entry.CurrentDuration!.Value);
        Assert.Equal(Today.AddDays(1), entry.CurrentWorkDate!.Value);
        Assert.Equal(2, entry.Audits.Count);
        Assert.Contains(entry.Audits, audit => audit.Duration.Value == 2m);
    }

    [Fact]
    public void Weekly_total_is_the_sum_of_current_durations_excluding_deleted_entries()
    {
        var owner = NewEmployeeId();
        var monday = ReadyEntry(owner, workDate: Today, hours: 7.5m);
        var tuesday = ApprovedEntry(owner, workDate: Today.AddDays(1), hours: 7.4m);
        var deleted = ReadyEntry(owner, workDate: Today.AddDays(2), hours: 4m);
        Assert.True(deleted.Delete(owner, CurrentWeek, Now.AddMinutes(1)).IsSuccess);

        var total = new[] { monday, tuesday, deleted }
            .Where(entry => entry.CurrentStatus != TimeEntryStatus.Deleted && CurrentWeek.Contains(entry.CurrentWorkDate!))
            .Sum(entry => entry.CurrentDuration!.Value);

        Assert.Equal(TimeEntryStatus.Deleted, deleted.CurrentStatus);
        Assert.Equal(14.9m, total);
    }
}
