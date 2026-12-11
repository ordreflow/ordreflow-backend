using System.Net;
using System.Net.Http.Json;
using Application.Commands;
using Application.Dtos;
using Application.Queries;
using Core.Tools.OperationResult;
using WebAPI.Contracts.TimeEntries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC10_CorrectEditableTimeEntry;

// UC-10: GET, PUT and DELETE /api/time_entries/{id}
[Collection(EndpointContractCollection.Name)]
public sealed class TimeEntryCorrectionHttpTests
{
    private readonly DispatcherApiFactory _factory;

    public TimeEntryCorrectionHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    [Fact]
    public async Task Correction_is_sent_for_the_signed_in_employee()
    {
        var employee = Employee();
        var id = Guid.NewGuid();
        var request = new UpdateTimeEntryRequest(new DateTime(2026, 10, 6), 3.5m, "Fixed", "ReadyForApproval");

        using var response = await _factory.ClientFor(employee).PutAsJsonAsync($"/api/time_entries/{id}", request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new UpdateTimeEntryCommand(id, employee.Id.Value, request.Date, 3.5m, "Fixed", "ReadyForApproval"), _factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Delete_is_sent_for_the_signed_in_employee()
    {
        var employee = Employee();
        var id = Guid.NewGuid();

        using var response = await _factory.ClientFor(employee).DeleteAsync($"/api/time_entries/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new DeleteTimeEntryCommand(id, employee.Id.Value), _factory.Commands.LastCommand);
    }

    [Theory]
    [InlineData("TimeEntryNotFound", HttpStatusCode.NotFound)]
    [InlineData("EntryOwnerMismatch", HttpStatusCode.BadRequest)]
    [InlineData("TimeEntryNotEditable", HttpStatusCode.BadRequest)]
    [InlineData("ConcurrencyConflict", HttpStatusCode.Conflict)]
    [InlineData("WorkPeriodForbidden", HttpStatusCode.Forbidden)]
    public async Task Application_errors_map_to_status_codes(string code, HttpStatusCode expected)
    {
        _factory.Commands.NextResult = Result.Failure(new Error(code, "Failed"));
        var client = _factory.ClientFor(Employee());

        using var update = await client.PutAsJsonAsync($"/api/time_entries/{Guid.NewGuid()}",
            new UpdateTimeEntryRequest(new DateTime(2026, 10, 6), 1m, null));
        using var delete = await client.DeleteAsync($"/api/time_entries/{Guid.NewGuid()}");

        Assert.Equal(expected, update.StatusCode);
        Assert.Equal(expected, delete.StatusCode);
    }

    [Fact]
    public async Task Anonymous_corrections_are_unauthorized()
    {
        var client = _factory.Anonymous();

        using var update = await client.PutAsJsonAsync($"/api/time_entries/{Guid.NewGuid()}",
            new UpdateTimeEntryRequest(new DateTime(2026, 10, 6), 1m, null));
        using var delete = await client.DeleteAsync($"/api/time_entries/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, update.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);
        Assert.Null(_factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Non_guid_id_does_not_match_the_route()
    {
        using var response = await _factory.ClientFor(Employee()).DeleteAsync("/api/time_entries/not-a-guid");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(_factory.Commands.LastCommand);
    }

    [Fact]
    public async Task One_entry_is_read_and_mapped_to_the_response()
    {
        var employee = Employee();
        var dto = new TimeEntryDto(Guid.NewGuid(), Guid.NewGuid(), new DateTime(2026, 10, 6), 2.5m, "Work",
            employee.Id.Value, "Rejected", "Wrong task");
        _factory.Queries.NextResult = Result<TimeEntryDto>.Success(dto);

        using var response = await _factory.ClientFor(employee).GetAsync($"/api/time_entries/{dto.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new GetTimeEntryQuery(employee.Id.Value, dto.Id), _factory.Queries.LastQuery);
        var body = await response.Content.ReadFromJsonAsync<TimeEntryResponse>();
        Assert.Equal(dto.Id, body!.Id);
        Assert.Equal(2.5m, body.Hours);
        Assert.Equal("Rejected", body.Status);
        Assert.Equal("Wrong task", body.RejectionReason);
    }

    [Fact]
    public async Task Hidden_entry_is_not_found()
    {
        _factory.Queries.NextResult = Result<TimeEntryDto>.Failure(new Error("TimeEntryNotFound", "Missing"));

        using var response = await _factory.ClientFor(Employee()).GetAsync($"/api/time_entries/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
