using Application.Handlers;
using Application.Queries;
using Domain.Aggregate;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC04_ReviewWeeklyEntriesAndTotals;

// UC-04: GetMyWeeklyTotalHandler
public sealed class GetMyWeeklyTotalHandlerTests
{
    private static readonly DateTime Monday = new(2026, 10, 5);
    private readonly InMemoryTimeEntries _entries = new();
    private readonly EmployeeId _me = EmployeeId.Create(Guid.NewGuid()).Value;

    private TimeEntry Add(EmployeeId owner, DateTime date, decimal hours)
    {
        var day = WorkDate.Create(DateOnly.FromDateTime(date)).Value;
        var entry = TimeEntry.Record(owner, TaskId.Create(Guid.NewGuid()).Value, day, Duration.Create(hours).Value,
            TimeEntryDescription.Create("Work").Value, WorkDatePeriod.Create(day, day).Value, Now).Value;
        _entries.Entries.Add(entry);
        return entry;
    }

    private Task<Core.Tools.OperationResult.Result<decimal>> Total(DateTime start, DateTime endExclusive) =>
        new GetMyWeeklyTotalHandler(_entries).HandleAsync(new GetMyWeeklyTotalQuery(_me.Value, start, endExclusive));

    [Fact]
    public async Task Total_sums_the_current_hours_of_the_week_from_monday_through_sunday()
    {
        Add(_me, Monday, 7.5m);
        Add(_me, Monday.AddDays(6), 3.7m);
        Add(_me, Monday.AddDays(7), 8m);   // next Monday
        Add(_me, Monday.AddDays(-1), 8m);  // previous Sunday
        Add(EmployeeId.Create(Guid.NewGuid()).Value, Monday, 8m);

        var result = await Total(Monday, Monday.AddDays(7));

        Assert.True(result.IsSuccess);
        Assert.Equal(11.2m, result.Value);
        Assert.Equal(_me, _entries.RequestedEmployee);
    }

    [Fact]
    public async Task Deleted_entries_do_not_count()
    {
        Add(_me, Monday, 2m);
        var deleted = Add(_me, Monday.AddDays(1), 5m);
        var day = deleted.CurrentWorkDate!;
        Assert.True(deleted.Delete(_me, WorkDatePeriod.Create(day, day).Value, Now.AddMinutes(1)).IsSuccess);

        Assert.Equal(2m, (await Total(Monday, Monday.AddDays(7))).Value);
    }

    [Fact]
    public async Task Week_without_entries_totals_zero()
    {
        Assert.Equal(0m, (await Total(Monday, Monday.AddDays(7))).Value);
    }

    [Theory]
    [InlineData(1, 8)]  // does not start on a Monday
    [InlineData(0, 6)]  // shorter than a week
    public async Task Range_must_be_one_week_starting_on_monday(int startOffset, int endOffset)
    {
        var result = await Total(Monday.AddDays(startOffset), Monday.AddDays(endOffset));

        Assert.Equal("InvalidDateRange", Code(result));
        Assert.Null(_entries.RequestedEmployee);
    }

    [Fact]
    public async Task Empty_employee_id_is_rejected()
    {
        var result = await new GetMyWeeklyTotalHandler(_entries)
            .HandleAsync(new GetMyWeeklyTotalQuery(Guid.Empty, Monday, Monday.AddDays(7)));

        Assert.Equal("EmployeeIdEmpty", Code(result));
    }
}
