using System.Net;
using System.Net.Http.Json;
using Application.Exports;
using Application.Queries;
using Core.Tools.OperationResult;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.WebTests.UC07_CreateApprovedTimeExport;

// UC-07: GET /api/exports, /api/exports/{id}, /api/exports/{id}/download and /api/exports/employees
[Collection(EndpointContractCollection.Name)]
public sealed class ExportReadHttpTests
{
    private readonly DispatcherApiFactory _factory;

    public ExportReadHttpTests(DispatcherApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private HttpClient Payroll(out Domain.Aggregate.Employee employee)
    {
        employee = Employee("Payroll", SystemPermission.Payroll);
        return _factory.ClientFor(employee);
    }

    private static ExportSummaryDto Summary(Guid id) => new(id, Guid.NewGuid(), new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), null, 2, 15m, null, null);

    [Fact]
    public async Task Download_returns_the_saved_csv_file()
    {
        var client = Payroll(out var payroll);
        var id = Guid.NewGuid();
        var csv = "﻿employee;hours\r\nAda;7.5\r\n"u8.ToArray();
        _factory.Queries.NextResult = Result<ExportDownloadDto>.Success(
            new ExportDownloadDto(id, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), csv));

        using var response = await client.GetAsync($"/api/exports/{id}/download");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new DownloadExportQuery(payroll.Id.Value, id), _factory.Queries.LastQuery);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"time-entries-20261001-20261031-{id}.csv", response.Content.Headers.ContentDisposition!.FileName);
        Assert.Equal(csv, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Downloading_an_unknown_export_is_not_found()
    {
        _factory.Queries.NextResult = Result<ExportDownloadDto>.Failure(new Error("ExportNotFound", "Missing"));

        using var response = await Payroll(out _).GetAsync($"/api/exports/{Guid.NewGuid()}/download");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/exports")]
    [InlineData("/api/exports/employees")]
    [InlineData("/api/exports/00000000-0000-0000-0000-000000000001")]
    [InlineData("/api/exports/00000000-0000-0000-0000-000000000001/download")]
    public async Task Employees_without_payroll_or_administrator_access_are_forbidden(string path)
    {
        using var response = await _factory.ClientFor(Employee("Manager", SystemPermission.DepartmentManager)).GetAsync(path);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(_factory.Queries.LastQuery);
    }

    [Fact]
    public async Task Administrator_may_read_exports()
    {
        _factory.Queries.NextResult = Result<IReadOnlyList<ExportSummaryDto>>.Success(Array.Empty<ExportSummaryDto>());

        using var response = await _factory.ClientFor(Employee("Admin", SystemPermission.Administrator)).GetAsync("/api/exports");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Export_list_is_paged()
    {
        var client = Payroll(out var payroll);
        var summary = Summary(Guid.NewGuid());
        _factory.Queries.NextResult = Result<IReadOnlyList<ExportSummaryDto>>.Success(new[] { summary });

        using var response = await client.GetAsync("/api/exports?page=2&pageSize=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ListExportsQuery(payroll.Id.Value, 2, 5), _factory.Queries.LastQuery);
        var page = await response.Content.ReadFromJsonAsync<ExportPage<ExportSummaryDto>>();
        Assert.Equal(2, page!.Page);
        Assert.Equal(5, page.PageSize);
        Assert.Equal(summary.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task Invalid_paging_is_a_bad_request()
    {
        _factory.Queries.NextResult = Result<IReadOnlyList<ExportSummaryDto>>.Failure(new Error("InvalidPage", "Bad page"));

        using var response = await Payroll(out _).GetAsync("/api/exports?page=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task One_export_is_read_with_its_entries()
    {
        var client = Payroll(out var payroll);
        var id = Guid.NewGuid();
        var entry = new ExportEntryDto(Guid.NewGuid(), Guid.NewGuid());
        _factory.Queries.NextResult = Result<ExportDetailsDto>.Success(new ExportDetailsDto(Summary(id), new[] { entry }));

        using var response = await client.GetAsync($"/api/exports/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new GetExportQuery(payroll.Id.Value, id), _factory.Queries.LastQuery);
        Assert.Contains(entry.TimeEntryId.ToString(), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Employee_options_are_searched_and_paged()
    {
        var client = Payroll(out var payroll);
        var option = new ExportEmployeeDto(Guid.NewGuid(), "Ada", "Active");
        _factory.Queries.NextResult = Result<IReadOnlyList<ExportEmployeeDto>>.Success(new[] { option });

        using var response = await client.GetAsync("/api/exports/employees?search=ada&page=3&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ExportEmployeesQuery(payroll.Id.Value, "ada", 3, 10), _factory.Queries.LastQuery);
        var page = await response.Content.ReadFromJsonAsync<ExportPage<ExportEmployeeDto>>();
        Assert.Equal(option, Assert.Single(page!.Items));
        Assert.Equal(3, page.Page);
    }
}
