using Application.Commands;
using Application.Exports;
using Application.Handlers;
using Application.Queries;
using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC07_CreateApprovedTimeExport;

// UC-07: CreateExportHandler, CloseExportTimeEntriesHandler and ExportReadHandlers, called directly.
public sealed class ExportHandlerTests
{
    private static readonly DateOnly From = new(2026, 10, 1);
    private static readonly DateOnly To = new(2026, 10, 31);
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryExports _exports = new();
    private readonly TestClock _clock = new(new DateTimeOffset(Now.AddHours(1)));
    private readonly Employee _payroll;

    public ExportHandlerTests() => _payroll = _accounts.Add(Employee("Payroll", SystemPermission.Payroll));

    private ExportAccess Access => new(_accounts);
    private CreateExportHandler Create => new(Access, _exports, _clock);
    private ExportReadHandlers Read => new(Access, _exports);

    private TimeEntry Approved(EmployeeId owner, DateOnly date, decimal hours = 7.5m)
    {
        var day = WorkDate.Create(date).Value;
        var entry = TimeEntry.Record(owner, TaskId.Create(Guid.NewGuid()).Value, day, Duration.Create(hours).Value,
            TimeEntryDescription.Create("Work").Value, WorkDatePeriod.Create(day, day).Value, Now).Value;
        Assert.True(entry.Approve(EmployeeId.Create(Guid.NewGuid()).Value, Now.AddMinutes(1), false).IsSuccess);
        _exports.Approved.Add(new ExportCandidate(entry, "Worker", "Task", "Category", "Department"));
        return entry;
    }

    private CreateExportCommand Request(Guid? id = null, Guid? employee = null, DateOnly? from = null, DateOnly? to = null) =>
        new(_payroll.Id.Value, id ?? Guid.NewGuid(), from ?? From, to ?? To, employee);

    // ---- CreateExportHandler ----

    [Fact]
    public async Task Payroll_creates_an_export_of_approved_entries()
    {
        var entry = Approved(EmployeeId.Create(Guid.NewGuid()).Value, From.AddDays(4));
        var request = Request();

        var result = await Create.HandleAsync(request);

        Assert.True(result.IsSuccess);
        var saved = Assert.Single(_exports.Saved);
        Assert.Equal(request.ExportId, saved.Id.Value);
        Assert.Equal(_payroll.Id, saved.ExportedBy);
        Assert.Equal(7.5m, result.Value.Export.TotalHours);
        Assert.Equal(entry.Id.Value, Assert.Single(result.Value.Entries).TimeEntryId);
        Assert.NotEmpty(saved.CsvContent);
    }

    [Fact]
    public async Task Repeating_the_same_request_returns_the_saved_export()
    {
        Approved(EmployeeId.Create(Guid.NewGuid()).Value, From);
        var request = Request();
        await Create.HandleAsync(request);

        var again = await Create.HandleAsync(request);

        Assert.True(again.IsSuccess);
        Assert.Single(_exports.Saved);
        Assert.Equal(request.ExportId, again.Value.Export.Id);
    }

    [Fact]
    public async Task Reusing_an_export_id_for_a_different_request_conflicts()
    {
        Approved(EmployeeId.Create(Guid.NewGuid()).Value, From);
        var request = Request();
        await Create.HandleAsync(request);

        var result = await Create.HandleAsync(request with { ToDate = To.AddDays(-1) });

        Assert.Equal("ExportRequestConflict", Code(result));
    }

    [Fact]
    public async Task Export_input_is_validated()
    {
        Assert.Equal("InvalidDateRange", Code(await Create.HandleAsync(Request(from: To, to: From))));
        Assert.Equal("ExportIdEmpty", Code(await Create.HandleAsync(Request(id: Guid.Empty))));
        Assert.Equal("EmployeeNotFound", Code(await Create.HandleAsync(Request(employee: Guid.NewGuid()))));
        Assert.Equal("NoApprovedEntries", Code(await Create.HandleAsync(Request())));
        Assert.Empty(_exports.Saved);
    }

    [Fact]
    public async Task Export_for_one_employee_only_includes_their_entries()
    {
        var chosen = EmployeeId.Create(Guid.NewGuid()).Value;
        _exports.KnownEmployees.Add(chosen);
        var mine = Approved(chosen, From);
        Approved(EmployeeId.Create(Guid.NewGuid()).Value, From);

        var result = await Create.HandleAsync(Request(employee: chosen.Value));

        Assert.Equal(mine.Id.Value, Assert.Single(result.Value.Entries).TimeEntryId);
        Assert.Equal(chosen.Value, result.Value.Export.EmployeeId);
    }

    [Theory]
    [InlineData(SystemPermission.Employee)]
    [InlineData(SystemPermission.DepartmentManager)]
    [InlineData(SystemPermission.CatagoryReviewer)]
    public async Task Only_payroll_or_administrators_may_export(SystemPermission permission)
    {
        var actor = _accounts.Add(Employee("Other", permission));

        var result = await Create.HandleAsync(Request() with { RequestedBy = actor.Id.Value });

        Assert.Equal("ExportForbidden", Code(result));
    }

    // ---- CloseExportTimeEntriesHandler ----

    [Fact]
    public async Task Closing_an_export_closes_its_entries_and_is_idempotent()
    {
        var entry = Approved(EmployeeId.Create(Guid.NewGuid()).Value, From);
        var request = Request();
        await Create.HandleAsync(request);
        _clock.Now = _clock.Now.AddMinutes(5);
        var handler = new CloseExportTimeEntriesHandler(Access, _exports, new ExportClosureDomainService(), _clock);

        var closed = await handler.HandleAsync(new CloseExportTimeEntriesCommand(_payroll.Id.Value, request.ExportId));
        var again = await handler.HandleAsync(new CloseExportTimeEntriesCommand(_payroll.Id.Value, request.ExportId));

        Assert.True(closed.IsSuccess);
        Assert.True(again.IsSuccess);
        Assert.Equal(TimeEntryStatus.Closed, entry.CurrentStatus);
        Assert.Equal(_payroll.Id, _exports.Saved[0].TimeEntriesClosedBy);
        Assert.Equal(3, entry.Audits.Count);
    }

    [Fact]
    public async Task Closing_an_unknown_export_is_not_found()
    {
        var handler = new CloseExportTimeEntriesHandler(Access, _exports, new ExportClosureDomainService(), _clock);

        Assert.Equal("ExportNotFound", Code(await handler.HandleAsync(new CloseExportTimeEntriesCommand(_payroll.Id.Value, Guid.NewGuid()))));
    }

    // ---- ExportReadHandlers ----

    [Fact]
    public async Task Export_is_read_and_downloaded_as_its_saved_file()
    {
        Approved(EmployeeId.Create(Guid.NewGuid()).Value, From);
        var request = Request();
        await Create.HandleAsync(request);

        var details = await Read.HandleAsync(new GetExportQuery(_payroll.Id.Value, request.ExportId));
        var download = await Read.HandleAsync(new DownloadExportQuery(_payroll.Id.Value, request.ExportId));

        Assert.Equal(request.ExportId, details.Value.Export.Id);
        Assert.Equal(From, download.Value.FromDate);
        Assert.Equal(To, download.Value.ToDate);
        Assert.Equal(_exports.Saved[0].CsvContent, download.Value.Content);
    }

    [Fact]
    public async Task Reading_an_unknown_export_is_not_found_and_others_are_forbidden()
    {
        var worker = _accounts.Add(Employee());

        Assert.Equal("ExportNotFound", Code(await Read.HandleAsync(new DownloadExportQuery(_payroll.Id.Value, Guid.NewGuid()))));
        Assert.Equal("ExportForbidden", Code(await Read.HandleAsync(new GetExportQuery(worker.Id.Value, Guid.NewGuid()))));
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Export_list_requires_valid_paging(int page, int pageSize)
    {
        Assert.Equal("InvalidPage", Code(await Read.HandleAsync(new ListExportsQuery(_payroll.Id.Value, page, pageSize))));
        Assert.Null(_exports.ListedPage);
    }

    [Fact]
    public async Task Export_list_passes_the_page_to_the_repository()
    {
        var result = await Read.HandleAsync(new ListExportsQuery(_payroll.Id.Value, 2, 10));

        Assert.True(result.IsSuccess);
        Assert.Equal((2, 10), _exports.ListedPage);
    }

    [Fact]
    public async Task Employee_options_trim_the_search_and_reject_long_searches()
    {
        _exports.EmployeeOptions.Add(new ExportEmployeeDto(Guid.NewGuid(), "Ada", "Active"));

        var found = await Read.HandleAsync(new ExportEmployeesQuery(_payroll.Id.Value, "  ada ", 1, 25));
        var tooLong = await Read.HandleAsync(new ExportEmployeesQuery(_payroll.Id.Value, new string('x', 201)));

        Assert.Equal("Ada", Assert.Single(found.Value).Name);
        Assert.Equal(("ada", 1, 25), _exports.EmployeeSearch);
        Assert.Equal("InvalidFilter", Code(tooLong));
    }
}
