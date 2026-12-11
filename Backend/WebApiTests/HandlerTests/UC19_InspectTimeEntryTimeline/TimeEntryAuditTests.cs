using Application.Handlers;
using Application.Queries;
using Domain.Aggregate;
using Domain.ValueObjects;
using WebApiTests.Shared.Fakes;
using WebApiTests.Shared.Fixtures;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC19_InspectTimeEntryTimeline;

public sealed class TimeEntryAuditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Owner_gets_all_versions_in_time_order_including_retained_deleted_history(bool deleted)
    {
        var owner = Employee();
        var reviewer = Employee();
        var date = WorkDate.Create(new DateOnly(2026, 10, 5)).Value;
        var period = WorkDatePeriod.Create(date, date).Value;
        var entry = TimeEntry.Record(owner.Id, TaskId.Create(Guid.NewGuid()).Value, date,
            Duration.Create(2m).Value, TimeEntryDescription.Create("Original").Value, period, Now).Value;
        Assert.True(entry.Reject(reviewer.Id, "Private rejection reason", Now.AddMinutes(1), false).IsSuccess);
        Assert.True(entry.Change(owner.Id, date, Duration.Create(3.5m).Value,
            TimeEntryDescription.Create("Corrected").Value, period, Now.AddMinutes(2)).IsSuccess);
        if (deleted)
            Assert.True(entry.Delete(owner.Id, period, Now.AddMinutes(3)).IsSuccess);
        else
        {
            Assert.True(entry.Approve(reviewer.Id, Now.AddMinutes(3), false).IsSuccess);
            Assert.True(entry.CloseForExport(entry.CurrentAudit!.Id, reviewer.Id, Now.AddMinutes(4)).IsSuccess);
        }

        // EF collection materialization does not promise chronological order.
        var unordered = entry.Audits.Reverse().ToArray();
        var loaded = PersistedTimeEntry.Create(owner.Id, unordered[0]).Value;
        foreach (var audit in unordered.Skip(1))
            Assert.True(PersistedTimeEntry.Append(loaded, audit).IsSuccess);
        var repository = new InMemoryTimeEntries();
        repository.Entries.Add(loaded);
        var revision = loaded.Revision;

        var result = await new GetTimeEntryAuditsHandler(repository).HandleAsync(
            new GetTimeEntryAuditsQuery(owner.Id.Value, entry.Id.Value));

        Assert.True(result.IsSuccess);
        var expected = entry.Audits.OrderBy(audit => audit.AuditTime).ToArray();
        Assert.Equal(expected.Length, result.Value.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            var actual = result.Value[i];
            var audit = expected[i];
            Assert.Equal(audit.Id.Value, actual.Id);
            Assert.Equal(entry.Id.Value, actual.TimeEntryId);
            Assert.Equal(audit.ActorId.Value, actual.ActorId);
            Assert.Equal(audit.AuditTime, actual.AuditTime);
            Assert.Equal(DateTimeKind.Utc, actual.AuditTime.Kind);
            Assert.Equal(audit.Status.ToString(), actual.Status);
            Assert.Equal(audit.TaskId.Value, actual.TaskId);
            Assert.Equal(date.Value, actual.WorkDate);
            Assert.Equal(audit.Duration.Value, actual.Duration);
            Assert.Equal(audit.Description.Value, actual.Description);
            Assert.Equal(audit.ClosedBy?.Value, actual.ClosedBy);
        }
        Assert.Equal(revision, loaded.Revision);
    }

    [Fact]
    public async Task Other_employees_cannot_read_the_history_and_missing_entries_are_not_found()
    {
        var owner = Employee();
        var date = WorkDate.Create(new DateOnly(2026, 10, 5)).Value;
        var entry = TimeEntry.Record(owner.Id, TaskId.Create(Guid.NewGuid()).Value, date,
            Duration.Create(2m).Value, TimeEntryDescription.Create("Work").Value,
            WorkDatePeriod.Create(date, date).Value, Now).Value;
        var repository = new InMemoryTimeEntries();
        repository.Entries.Add(entry);
        var handler = new GetTimeEntryAuditsHandler(repository);

        var forbidden = await handler.HandleAsync(new GetTimeEntryAuditsQuery(Guid.NewGuid(), entry.Id.Value));
        var missing = await handler.HandleAsync(new GetTimeEntryAuditsQuery(owner.Id.Value, Guid.NewGuid()));

        Assert.Equal("TimeEntryAccessForbidden", Assert.Single(forbidden.Errors).Code);
        Assert.Equal("TimeEntryNotFound", Assert.Single(missing.Errors).Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Empty_identifiers_are_rejected(bool emptyActor)
    {
        var result = await new GetTimeEntryAuditsHandler(new InMemoryTimeEntries()).HandleAsync(
            new GetTimeEntryAuditsQuery(emptyActor ? Guid.Empty : Guid.NewGuid(),
                emptyActor ? Guid.NewGuid() : Guid.Empty));

        Assert.True(result.IsFailure);
        Assert.NotEmpty(result.Errors);
    }
}
