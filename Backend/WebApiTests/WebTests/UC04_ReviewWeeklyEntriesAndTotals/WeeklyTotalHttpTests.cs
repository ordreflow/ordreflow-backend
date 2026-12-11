using System.Net;
using System.Net.Http.Json;
using Application.Queries;
using Core.Tools.OperationResult;
using Domain.ValueObjects;
using WebAPI.Contracts.TimeEntries;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC04_ReviewWeeklyEntriesAndTotals;

// UC-04: GET /api/time_entries/weekly-total
[Collection(EndpointContractCollection.Name)]
public sealed class WeeklyTotalHttpTests
{
    private const string Path = "/api/time_entries/weekly-total?fromDate=2026-10-05&toDate=2026-10-11";
    private readonly DispatcherApiFactory _factory;

    public WeeklyTotalHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorized()
    {
        using var response = await _factory.Anonymous().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(_factory.Queries.LastQuery);
    }

    [Fact]
    public async Task Employee_without_employee_access_is_forbidden_before_dispatch()
    {
        var employee = Employee();
        employee.RevokePermission(SystemPermission.Employee);

        using var response = await _factory.ClientFor(employee).GetAsync(Path);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(_factory.Queries.LastQuery);
    }

    [Fact]
    public async Task Total_is_requested_for_the_signed_in_employee_with_an_exclusive_week_end()
    {
        var employee = Employee();
        _factory.Queries.NextResult = Result<decimal>.Success(37.5m);

        using var response = await _factory.ClientFor(employee).GetAsync(Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var query = Assert.IsType<GetMyWeeklyTotalQuery>(_factory.Queries.LastQuery);
        Assert.Equal(employee.Id.Value, query.EmployeeId);
        Assert.Equal(new DateTime(2026, 10, 5), query.WeekStart);
        Assert.Equal(new DateTime(2026, 10, 12), query.WeekEndExclusive);
        var body = await response.Content.ReadFromJsonAsync<WeeklyTotalResponse>();
        Assert.Equal(new WeeklyTotalResponse(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 11), 37.5m), body);
    }

    [Fact]
    public async Task Invalid_week_is_a_bad_request()
    {
        _factory.Queries.NextResult = Result<decimal>.Failure(new Error("InvalidDateRange", "Not a week."));

        using var response = await _factory.ClientFor(Employee()).GetAsync(Path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
