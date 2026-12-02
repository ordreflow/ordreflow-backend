using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC06_SignInLocally;

// UC-06: Sign in locally (#53)
// Password verification lives in Persistence; these tests cover the domain facts the login decision relies on.
public sealed class SignInLocallyTests
{
    private readonly TimeRegistrationDomainService _service = new();

    [Fact]
    public void Active_employee_holds_the_employee_access_required_to_sign_in()
    {
        var employee = NewEmployee();

        Assert.Equal(EmployeeStatus.Active, employee.Status);
        Assert.True(employee.HasPermission(SystemPermission.Employee));
        Assert.True(_service.ValidateEmployee(employee).IsSuccess);
    }

    [Fact]
    public void Deactivated_employee_is_not_allowed_in()
    {
        var employee = NewEmployee(SystemPermission.Administrator);

        employee.Deactivate();

        Assert.Equal(EmployeeStatus.Deactivated, employee.Status);
        Assert.Equal("EmployeeAccessForbidden", Code(_service.ValidateEmployee(employee)));
    }

    [Fact]
    public void Employee_without_the_employee_grant_is_not_allowed_in()
    {
        var employee = NewEmployee(SystemPermission.Payroll);

        employee.RevokePermission(SystemPermission.Employee);

        Assert.False(employee.HasPermission(SystemPermission.Employee));
        Assert.False(employee.CanExportTimeEntries());
        Assert.Equal("EmployeeAccessForbidden", Code(_service.ValidateEmployee(employee)));
    }

    [Fact]
    public void Unknown_employee_is_not_allowed_in()
    {
        Assert.Equal("EmployeeAccessForbidden", Code(_service.ValidateEmployee(null)));
    }

    [Fact]
    public void Sign_in_email_is_matched_case_insensitively()
    {
        Assert.Equal(EmailAddress.Create("ADA@example.com").Value, EmailAddress.Create("ada@EXAMPLE.com").Value);
    }
}
