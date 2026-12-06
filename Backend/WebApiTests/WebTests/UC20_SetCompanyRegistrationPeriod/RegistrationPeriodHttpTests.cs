using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.RegistrationPeriods;
using WebApiTests.Shared.Factories;
using WebAPI.Contracts.Accounts;

namespace WebApiTests.WebTests.UC20_SetCompanyRegistrationPeriod;

// UC-20 Set the company registration period (FR-25, SEC-03), through the real HTTP pipeline.
public sealed class RegistrationPeriodHttpTests(TestWebAppFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Administrator_sets_the_period_and_every_employee_can_read_it()
    {
        var admin = await AdminAsync();
        var employee = await NewEmployeeAsync(admin);

        var set = await admin.PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest("CustomMonthly", 18));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);

        var seen = await employee.GetFromJsonAsync<RegistrationPeriodDto>("/api/registration-period");
        Assert.True(seen!.Configured);
        Assert.Equal(("CustomMonthly", 18), (seen.Interval, seen.CutoffDay));
        Assert.True(seen.OpenFrom <= seen.Today && seen.Today <= seen.OpenThrough);
        Assert.Equal(18, seen.OpenThrough!.Value.Day);

        await admin.PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest("Weekly"));
        var weekly = await employee.GetFromJsonAsync<RegistrationPeriodDto>("/api/registration-period");
        Assert.Equal(("Weekly", (int?)null), (weekly!.Interval, weekly.CutoffDay));
        Assert.Equal(DayOfWeek.Monday, weekly.OpenFrom!.Value.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, weekly.OpenThrough!.Value.DayOfWeek);
    }

    [Theory]
    [InlineData("Yearly", null, "InvalidInterval")]
    [InlineData("CustomMonthly", null, "InvalidDayInMonth")]
    [InlineData("CustomMonthly", 29, "InvalidDayInMonth")]
    [InlineData("Daily", 5, "InvalidDayInMonth")]
    public async Task Invalid_settings_return_400(string interval, int? cutoff, string code)
    {
        var admin = await AdminAsync();

        var response = await admin.PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest(interval, cutoff));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.EnumerateArray().First().GetProperty("code").GetString());
    }

    // SEC-01/SEC-03: only the API decides who may change the period.
    [Theory]
    [InlineData("Employee")]
    [InlineData("DepartmentManager")]
    [InlineData("Payroll")]
    public async Task Non_administrators_cannot_change_the_period(string permission)
    {
        var admin = await AdminAsync();
        await admin.PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest("Monthly"));
        var actor = await NewEmployeeAsync(admin, permission);

        var response = await actor.PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest("Daily"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Monthly", (await actor.GetFromJsonAsync<RegistrationPeriodDto>("/api/registration-period"))!.Interval);
    }

    [Fact]
    public async Task Anonymous_callers_get_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().GetAsync("/api/registration-period")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Anonymous().PutAsJsonAsync("/api/registration-period", new SetRegistrationPeriodRequest("Daily"))).StatusCode);
    }

    private Task<HttpClient> AdminAsync() => LoginAsync(TestWebAppFactory.AdminEmail, TestWebAppFactory.AdminPassword);

    private async Task<HttpClient> NewEmployeeAsync(HttpClient admin, string permission = "Employee")
    {
        var email = $"period-{Guid.NewGuid():N}@test.local";
        var created = await admin.PostAsJsonAsync("/api/employees",
            new CreateEmployeeRequest("Period Tester", email, Password, null, [permission]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await LoginAsync(email, Password);
    }
}
