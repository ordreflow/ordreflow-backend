using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC14_QueueAndSynchronizeOfflineTime;

// UC-14: Queue and synchronize offline time (#99)
// The offline queue lives in the frontend. When queued entries are synchronized, the backend applies the
// normal domain rules at sync time; these tests cover the rules a sync depends on.
public sealed class QueueAndSynchronizeOfflineTimeTests
{
    private readonly TimeRegistrationDomainService _service = new();
    private static readonly TimeRegistrationAccess InAudience = new(true, false, false);

    [Fact]
    public void Queued_entry_is_accepted_when_its_date_is_still_in_the_permitted_period()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var synced = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(2m), Text("Offline"),
            InAudience, CurrentWeek, Now.AddHours(3));

        Assert.True(synced.IsSuccess);
        Assert.Equal(Today, synced.Value.CurrentWorkDate!.Value);
    }

    [Fact]
    public void Queued_entry_is_rejected_when_the_period_closed_before_it_was_synchronized()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);
        var nextWeek = Period(Today.AddDays(7), Today.AddDays(13));

        var synced = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(2m), Text("Offline"),
            InAudience, nextWeek, Now.AddDays(7));

        Assert.Equal("WorkDateNotPermitted", Code(synced));
    }

    [Fact]
    public void Queued_entry_is_rejected_when_the_work_was_closed_while_offline()
    {
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);
        Assert.True(department.CloseTask(category.Id, task.Id, Now.AddHours(1)).IsSuccess);

        var synced = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(2m), Text(),
            InAudience, CurrentWeek, Now.AddHours(2));

        Assert.Equal("TaskClosed", Code(synced));
    }

    [Fact]
    public void Stale_queued_correction_older_than_the_current_version_is_rejected()
    {
        var owner = NewEmployeeId();
        var entry = ReadyEntry(owner);
        Assert.True(entry.Change(owner, Date(Today), Hours(3m), Text("Online edit"), CurrentWeek, Now.AddMinutes(10)).IsSuccess);

        var stale = entry.Change(owner, Date(Today), Hours(1m), Text("Offline edit"), CurrentWeek, Now.AddMinutes(5));

        Assert.Equal("AuditTimeNotIncreasing", Code(stale));
        Assert.Equal(3m, entry.CurrentDuration!.Value);
    }

    [Fact]
    public void Queued_correction_is_rejected_when_the_entry_was_approved_while_offline()
    {
        var owner = NewEmployeeId();
        var entry = ApprovedEntry(owner);

        var synced = entry.Change(owner, Date(Today), Hours(1m), Text("Offline edit"), CurrentWeek, Now.AddMinutes(5));

        Assert.Equal("TimeEntryNotEditable", Code(synced));
    }
}
