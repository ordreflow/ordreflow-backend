using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC07_CreateApprovedTimeExport;

// UC-07: Create an approved-time export (#54)
public sealed class CreateApprovedTimeExportTests
{
    private static readonly DateTime CreatedAt = Now.AddMinutes(5);
    private static readonly DateTime ClosedAt = Now.AddMinutes(10);
    private static readonly byte[] Csv = "employee;hours\n"u8.ToArray();
    private readonly ExportClosureDomainService _closure = new();

    private static Result<Export> CreateExport(IReadOnlyCollection<TimeEntry> entries, EmployeeId? selected = null,
        DateOnly? from = null, DateOnly? to = null, byte[]? csv = null, DateTime? at = null) =>
        Export.Create(ExportId.Create(Guid.NewGuid()).Value, NewEmployeeId(), from ?? Today, to ?? Today.AddDays(6),
            selected, entries, csv ?? Csv, at ?? CreatedAt);

    [Fact]
    public void Export_snapshots_approved_entries_and_totals_their_hours()
    {
        var entries = new[] { ApprovedEntry(NewEmployeeId(), Today, 7.5m), ApprovedEntry(NewEmployeeId(), Today.AddDays(1), 3.7m) };

        var result = CreateExport(entries);

        Assert.True(result.IsSuccess);
        var export = result.Value;
        Assert.Equal(11.2m, export.TotalHours);
        Assert.Equal(1, export.Revision);
        Assert.Equal(2, export.TimeEntries.Count);
        Assert.All(entries, entry => Assert.Contains(export.TimeEntries,
            item => item.TimeEntryId == entry.Id && item.TimeEntryAuditId == entry.CurrentAudit!.Id));
        Assert.Null(export.TimeEntriesClosedAtUtc);
    }

    [Fact]
    public void Creating_an_export_does_not_close_its_entries()
    {
        var entry = ApprovedEntry(NewEmployeeId());

        Assert.True(CreateExport(new[] { entry }).IsSuccess);

        Assert.Equal(TimeEntryStatus.Approved, entry.CurrentStatus);
    }

    [Fact]
    public void Export_without_entries_is_rejected()
    {
        Assert.Equal("NoApprovedEntries", Code(CreateExport(Array.Empty<TimeEntry>())));
    }

    [Fact]
    public void Entries_that_are_not_approved_are_ineligible()
    {
        Assert.Equal("ExportSelectionConflict", Code(CreateExport(new[] { ReadyEntry(NewEmployeeId()) })));
        Assert.Equal("ExportSelectionConflict", Code(CreateExport(new[] { RejectedEntry(NewEmployeeId()) })));
    }

    [Fact]
    public void Entries_outside_the_date_range_or_for_another_employee_are_ineligible()
    {
        var entry = ApprovedEntry(NewEmployeeId(), Today);

        Assert.Equal("ExportSelectionConflict", Code(CreateExport(new[] { entry }, from: Today.AddDays(1))));
        Assert.Equal("ExportSelectionConflict", Code(CreateExport(new[] { entry }, selected: NewEmployeeId())));
        Assert.True(CreateExport(new[] { entry }, selected: entry.EmployeeId).IsSuccess);
    }

    [Fact]
    public void Entry_may_only_appear_once_in_an_export()
    {
        var entry = ApprovedEntry(NewEmployeeId());

        Assert.Equal("DuplicateExportEntry", Code(CreateExport(new[] { entry, entry })));
    }

    [Fact]
    public void Export_requires_a_valid_range_a_utc_time_and_file_content()
    {
        var entries = new[] { ApprovedEntry(NewEmployeeId()) };

        Assert.Equal("InvalidDateRange", Code(CreateExport(entries, from: Today, to: Today.AddDays(-1))));
        Assert.Equal("ExportTimeUtcRequired", Code(CreateExport(entries, at: DateTime.SpecifyKind(CreatedAt, DateTimeKind.Local))));
        Assert.Equal("ExportContentRequired", Code(CreateExport(entries, csv: Array.Empty<byte>())));
    }

    [Fact]
    public void Export_file_cannot_be_changed_after_creation()
    {
        var csv = "a;b"u8.ToArray();
        var export = CreateExport(new[] { ApprovedEntry(NewEmployeeId()) }, csv: csv).Value;

        csv[0] = (byte)'z';
        export.CsvContent[0] = (byte)'z';

        Assert.Equal("a;b"u8.ToArray(), export.CsvContent);
    }

    [Fact]
    public void Closing_an_export_closes_every_entry_once()
    {
        var actor = NewEmployeeId();
        var entries = new[] { ApprovedEntry(NewEmployeeId()), ApprovedEntry(NewEmployeeId(), Today.AddDays(1)) };
        var export = CreateExport(entries).Value;

        Assert.True(_closure.Close(export, entries, actor, ClosedAt).IsSuccess);

        Assert.All(entries, entry =>
        {
            Assert.Equal(TimeEntryStatus.Closed, entry.CurrentStatus);
            Assert.Equal(actor, entry.CurrentAudit!.ClosedBy);
        });
        Assert.Equal(actor, export.TimeEntriesClosedBy);
        Assert.Equal(ClosedAt, export.TimeEntriesClosedAtUtc);
        Assert.Equal(2, export.Revision);

        Assert.True(_closure.Close(export, entries, actor, ClosedAt.AddMinutes(1)).IsSuccess);
        Assert.Equal(2, export.Revision);
    }

    [Fact]
    public void Closing_with_an_incomplete_selection_closes_nothing()
    {
        var entries = new[] { ApprovedEntry(NewEmployeeId()), ApprovedEntry(NewEmployeeId()) };
        var export = CreateExport(entries).Value;

        var result = _closure.Close(export, new[] { entries[0] }, NewEmployeeId(), ClosedAt);

        Assert.Equal("ExportSelectionConflict", Code(result));
        Assert.All(entries, entry => Assert.Equal(TimeEntryStatus.Approved, entry.CurrentStatus));
        Assert.Null(export.TimeEntriesClosedAtUtc);
    }

    [Fact]
    public void Closing_cannot_happen_before_the_export_was_created()
    {
        var entries = new[] { ApprovedEntry(NewEmployeeId()) };
        var export = CreateExport(entries).Value;

        Assert.Equal("ExportClosureInvalid", Code(_closure.Close(export, entries, NewEmployeeId(), CreatedAt.AddMinutes(-1))));
    }

    [Fact]
    public void Export_recognises_a_repeated_request()
    {
        var actor = NewEmployeeId();
        var export = Export.Create(ExportId.Create(Guid.NewGuid()).Value, actor, Today, Today.AddDays(6), null,
            new[] { ApprovedEntry(NewEmployeeId()) }, Csv, CreatedAt).Value;

        Assert.True(export.MatchesRequest(actor, Today, Today.AddDays(6), null));
        Assert.False(export.MatchesRequest(NewEmployeeId(), Today, Today.AddDays(6), null));
    }
}
