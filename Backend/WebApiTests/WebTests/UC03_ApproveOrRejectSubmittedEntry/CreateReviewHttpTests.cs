using System.Net;
using System.Net.Http.Json;
using Application.Commands;
using Core.Tools.OperationResult;
using Domain.ValueObjects;
using WebAPI.Contracts.TimeEntries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC03_ApproveOrRejectSubmittedEntry;

// UC-03: POST /api/time_entries/{id}/review with a decision in the body
[Collection(EndpointContractCollection.Name)]
public sealed class CreateReviewHttpTests
{
    private readonly DispatcherApiFactory _factory;

    public CreateReviewHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private HttpClient Reviewer(out Domain.Aggregate.Employee reviewer)
    {
        reviewer = Employee("Reviewer", SystemPermission.CatagoryReviewer);
        return _factory.ClientFor(reviewer);
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("ACCEPT")]
    public async Task Approve_decision_dispatches_an_approval(string decision)
    {
        var client = Reviewer(out var reviewer);
        var id = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync($"/api/time_entries/{id}/review", new ReviewTimeEntryRequest(decision, null));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new ApproveTimeEntryCommand(id, reviewer.Id.Value), _factory.Commands.LastCommand);
    }

    [Theory]
    [InlineData("reject")]
    [InlineData("Return")]
    public async Task Reject_decision_dispatches_a_rejection_with_the_reason(string decision)
    {
        var client = Reviewer(out var reviewer);
        var id = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync($"/api/time_entries/{id}/review", new ReviewTimeEntryRequest(decision, "Wrong task"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(new RejectTimeEntryCommand(id, reviewer.Id.Value, "Wrong task"), _factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Unknown_decision_is_a_bad_request_without_dispatch()
    {
        using var response = await Reviewer(out _).PostAsJsonAsync($"/api/time_entries/{Guid.NewGuid()}/review",
            new ReviewTimeEntryRequest("maybe", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("InvalidDecision", await response.Content.ReadAsStringAsync());
        Assert.Null(_factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Employee_without_reviewer_access_is_forbidden()
    {
        using var response = await _factory.ClientFor(Employee()).PostAsJsonAsync($"/api/time_entries/{Guid.NewGuid()}/review",
            new ReviewTimeEntryRequest("approve", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(_factory.Commands.LastCommand);
    }

    [Fact]
    public async Task Out_of_scope_review_from_the_application_is_forbidden()
    {
        _factory.Commands.NextResult = Result.Failure(new Error("ReviewScopeForbidden", "Not assigned"));

        using var response = await Reviewer(out _).PostAsJsonAsync($"/api/time_entries/{Guid.NewGuid()}/review",
            new ReviewTimeEntryRequest("approve", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
