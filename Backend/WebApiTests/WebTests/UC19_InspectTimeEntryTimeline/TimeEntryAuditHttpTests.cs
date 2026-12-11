using System.Net;
using System.Net.Http.Json;
using Application.Dtos;
using Application.Queries;
using Core.Tools.OperationResult;
using WebAPI.Contracts.TimeEntries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC19_InspectTimeEntryTimeline;

[Collection(EndpointContractCollection.Name)]
public sealed class TimeEntryAuditHttpTests
{
    private readonly DispatcherApiFactory _factory;

    public TimeEntryAuditHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    [Fact]
    public async Task Audits_are_requested_for_the_authenticated_owner_and_serialized_without_review_reasons()
    {
        var owner = Employee();
        var dto = new TimeEntryAuditDto(Guid.NewGuid(), Guid.NewGuid(), owner.Id.Value, Now, "Closed",
            Guid.NewGuid(), new DateOnly(2026, 10, 5), 3.5m, "Work", owner.Id.Value);
        _factory.Queries.NextResult = Result<IReadOnlyList<TimeEntryAuditDto>>.Success(new[] { dto });

        using var response = await _factory.ClientFor(owner).GetAsync($"/api/time_entries/{dto.TimeEntryId}/audits");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new GetTimeEntryAuditsQuery(owner.Id.Value, dto.TimeEntryId), _factory.Queries.LastQuery);
        var body = await response.Content.ReadFromJsonAsync<GetTimeEntryAuditsResponse>();
        Assert.Equal(new TimeEntryAuditResponse(dto.Id, dto.TimeEntryId, dto.ActorId, dto.AuditTime,
            dto.Status, dto.TaskId, dto.WorkDate, dto.Duration, dto.Description, dto.ClosedBy), Assert.Single(body!.Items));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("2026-10-05T08:00:00Z", json);
        Assert.Contains("\"workDate\":\"2026-10-05\"", json);
        Assert.DoesNotContain("reason", json, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("TimeEntryNotFound", HttpStatusCode.NotFound)]
    [InlineData("TimeEntryAccessForbidden", HttpStatusCode.Forbidden)]
    [InlineData("InvalidTimeEntryId", HttpStatusCode.BadRequest)]
    public async Task Application_errors_map_to_http_status(string code, HttpStatusCode expected)
    {
        _factory.Queries.NextResult = Result<IReadOnlyList<TimeEntryAuditDto>>.Failure(new Error(code, "Failed"));

        using var response = await _factory.ClientFor(Employee()).GetAsync($"/api/time_entries/{Guid.NewGuid()}/audits");

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_unauthorized_without_dispatching()
    {
        using var response = await _factory.Anonymous().GetAsync($"/api/time_entries/{Guid.NewGuid()}/audits");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(_factory.Queries.LastQuery);
    }
}
