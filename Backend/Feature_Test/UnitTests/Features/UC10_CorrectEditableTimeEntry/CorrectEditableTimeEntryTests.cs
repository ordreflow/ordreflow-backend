using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC10_CorrectEditableTimeEntry;

// UC-10: Correct an editable time entry (#57)
public sealed class CorrectEditableTimeEntryTests
{
    private static readonly DateTime ChangedAt = Now.AddMinutes(10);

    [Fact]
    public void Owner_corrects_a_submitted_entry_as_a_new_version()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner, hours: 2m);
        var taskId = entry.CurrentTaskId;

        var result = entry.Change(owner, Date(Today.AddDays(2)), Hours(4m), Text("Fixed"), CurrentWeek, ChangedAt);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, entry.Revision);
        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
        Assert.Equal(taskId, entry.CurrentTaskId);
        Assert.Equal(4m, entry.CurrentDuration!.Value);
        Assert.Equal("Fixed", entry.CurrentAudit!.Description.Value);
        Assert.Equal(2, entry.Audits.Count);
    }

    [Fact]
    public void Correcting_a_rejected_entry_submits_it_again()
    {
        var owner = NewEmployeeId();
        var entry = RejectedEntry(owner);

        Assert.True(entry.Change(owner, Date(Today), Hours(1m), Text("Fixed"), CurrentWeek, ChangedAt).IsSuccess);

        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
    }

    [Fact]
    public void Approved_entry_can_neither_be_changed_nor_deleted()
    {
        var owner = NewEmployeeId();
        var entry = ApprovedEntry(owner);

        Assert.Equal("TimeEntryNotEditable", Code(entry.Change(owner, Date(Today), Hours(1m), Text(), CurrentWeek, ChangedAt)));
        Assert.Equal("TimeEntryNotEditable", Code(entry.Delete(owner, CurrentWeek, ChangedAt)));
        Assert.Equal(TimeEntryStatus.Approved, entry.CurrentStatus);
    }

    [Fact]
    public void Closed_entry_is_locked()
    {
        var owner = NewEmployeeId();
        var entry = ApprovedEntry(owner);
        Assert.True(entry.CloseForExport(entry.CurrentAudit!.Id, NewEmployeeId(), Now.AddMinutes(5)).IsSuccess);

        Assert.Equal("TimeEntryNotEditable", Code(entry.Change(owner, Date(Today), Hours(1m), Text(), CurrentWeek, ChangedAt)));
    }

    [Fact]
    public void Only_the_owner_can_correct_an_entry()
    {
        var entry = ReadyEntry(NewEmployeeId());

        Assert.Equal("EntryOwnerMismatch", Code(entry.Change(NewEmployeeId(), Date(Today), Hours(1m), Text(), CurrentWeek, ChangedAt)));
        Assert.Equal("EntryOwnerMismatch", Code(entry.Delete(NewEmployeeId(), CurrentWeek, ChangedAt)));
        Assert.Equal(1, entry.Revision);
    }

    [Fact]
    public void Both_the_current_and_the_new_date_must_be_in_the_permitted_period()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner);

        var toOutside = entry.Change(owner, Date(Today.AddDays(7)), Hours(1m), Text(), CurrentWeek, ChangedAt);
        var fromOutside = entry.Change(owner, Date(Today.AddDays(8)), Hours(1m), Text(),
            Period(Today.AddDays(7), Today.AddDays(13)), ChangedAt);

        Assert.Equal("WorkDateNotPermitted", Code(toOutside));
        Assert.Equal("WorkDateNotPermitted", Code(fromOutside));
    }

    [Fact]
    public void Correction_must_be_later_than_the_current_version()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner);

        var result = entry.Change(owner, Date(Today), Hours(1m), Text(), CurrentWeek, Now);

        Assert.Equal("AuditTimeNotIncreasing", Code(result));
    }

    [Fact]
    public void Deleting_keeps_the_history_and_locks_the_entry()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner);

        Assert.True(entry.Delete(owner, CurrentWeek, ChangedAt).IsSuccess);

        Assert.Equal(TimeEntryStatus.Deleted, entry.CurrentStatus);
        Assert.Equal(2, entry.Audits.Count);
        Assert.Equal("TimeEntryNotEditable", Code(entry.Change(owner, Date(Today), Hours(1m), Text(), CurrentWeek, ChangedAt.AddMinutes(1))));
    }

    [Fact]
    public void Entry_outside_the_permitted_period_cannot_be_deleted()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner);

        Assert.Equal("WorkDateNotPermitted", Code(entry.Delete(owner, Period(Today.AddDays(7), Today.AddDays(13)), ChangedAt)));
    }
}
