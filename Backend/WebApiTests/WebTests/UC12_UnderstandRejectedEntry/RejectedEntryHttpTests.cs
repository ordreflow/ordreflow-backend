using System.Net;
using System.Net.Http.Json;
using Application.Commands;
using Application.Dtos;
using Application.Queries;
using Core.Tools.OperationResult;
using WebAPI.Contracts.TimeEntries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC12_UnderstandRejectedEntry;

// UC-12: POST /api/time_entries/{id}/resubmit and GET /api/time_entries/{id}/reviews
[Collection(EndpointContractCollection.Name)]
public sealed class RejectedEntryHttpTests
{
    private readonly DispatcherApiFactory _factory;

    public RejectedEntryHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    [Fact]
    public async Task Resubmit_is_sent_for_the_signed_in_employee()
    {
        var employee = Employee();
        var id = Guid.NewGuid();

        using var response = await _factory.ClientFor(employee).PostAsync($"/api/time_entries/{id}/resubmit", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new ResubmitTimeEntryCommand(id, employee.Id.Value), _factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Resubmitting_an_entry_that_is_not_rejected_is_a_bad_request()
    {
        _factory.Commands.NextResult = Result.Failure(new Error("TimeEntryNotRejected", "Not rejected"));

        using var response = await _factory.ClientFor(Employee()).PostAsync($"/api/time_entries/{Guid.NewGuid()}/resubmit", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Review_history_is_returned_with_reasons()
    {
        var employee = Employee();
        var entryId = Guid.NewGuid();
        var reviewedAt = new DateTime(2026, 10, 6, 9, 0, 0, DateTimeKind.Utc);
        _factory.Queries.NextResult = Result<IReadOnlyList<TimeEntryReviewDto>>.Success(new[]
        {
            new TimeEntryReviewDto(Guid.NewGuid(), entryId, "Rejected", "Wrong task", reviewedAt),
            new TimeEntryReviewDto(Guid.NewGuid(), entryId, "Approved", null, reviewedAt.AddHours(1))
        });

        using var response = await _factory.ClientFor(employee).GetAsync($"/api/time_entries/{entryId}/reviews");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new GetTimeEntryReviewsQuery(employee.Id.Value, entryId), _factory.Queries.LastQuery);
        var body = await response.Content.ReadFromJsonAsync<GetTimeEntryReviewsResponse>();
        Assert.Equal(new[] { "Rejected", "Approved" }, body!.Items.Select(item => item.Decision));
        Assert.Equal("Wrong task", body.Items.First().Reason);
        Assert.All(body.Items, item => Assert.Equal(entryId, item.TimeEntryId));
    }

    [Fact]
    public async Task Review_history_of_a_hidden_entry_is_not_found()
    {
        _factory.Queries.NextResult = Result<IReadOnlyList<TimeEntryReviewDto>>.Failure(new Error("TimeEntryNotFound", "Missing"));

        using var response = await _factory.ClientFor(Employee()).GetAsync($"/api/time_entries/{Guid.NewGuid()}/reviews");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_unauthorized()
    {
        var client = _factory.Anonymous();

        using var resubmit = await client.PostAsync($"/api/time_entries/{Guid.NewGuid()}/resubmit", null);
        using var reviews = await client.GetAsync($"/api/time_entries/{Guid.NewGuid()}/reviews");

        Assert.Equal(HttpStatusCode.Unauthorized, resubmit.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reviews.StatusCode);
    }
}
