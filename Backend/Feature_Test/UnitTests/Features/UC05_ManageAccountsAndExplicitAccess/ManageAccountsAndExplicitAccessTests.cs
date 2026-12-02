using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC05_ManageAccountsAndExplicitAccess;

// UC-05: Manage accounts and explicit access (#52)
public sealed class ManageAccountsAndExplicitAccessTests
{
    private readonly DepartmentStaffingDomainService _staffing = new();

    [Fact]
    public void New_account_is_active_with_only_employee_access_and_a_normalized_email()
    {
        var result = Employee.Create("  Ada Lovelace ", " Ada@Example.COM ", Now);

        Assert.True(result.IsSuccess);
        var employee = result.Value;
        Assert.Equal("Ada Lovelace", employee.Name.Value);
        Assert.Equal("ada@example.com", employee.Email.Value);
        Assert.Equal(EmployeeStatus.Active, employee.Status);
        Assert.Equal(SystemPermission.Employee, Assert.Single(employee.Accesses).Permission);
    }

    [Theory]
    [InlineData("", "ada@example.com", "PersonNameEmpty")]
    [InlineData("Ada", "", "EmailEmpty")]
    [InlineData("Ada", "not-an-email", "EmailInvalid")]
    public void Account_requires_a_name_and_a_valid_email(string name, string email, string expectedCode)
    {
        Assert.Equal(expectedCode, Code(Employee.Create(name, email, Now)));
    }

    [Fact]
    public void Account_creation_time_must_be_utc()
    {
        Assert.Equal("CreatedAtUtcRequired", Code(Employee.Create("Ada", "ada@example.com", DateTime.SpecifyKind(Now, DateTimeKind.Local))));
    }

    [Fact]
    public void Granting_the_same_permission_twice_keeps_one_grant()
    {
        var employee = NewEmployee(SystemPermission.Payroll);

        Assert.True(employee.GrantPermission(SystemPermission.Payroll).IsSuccess);

        Assert.Single(employee.Accesses, access => access.Permission == SystemPermission.Payroll);
    }

    [Fact]
    public void Invalid_permission_is_rejected()
    {
        var employee = NewEmployee();

        Assert.Equal("InvalidSystemPermission", Code(employee.GrantPermission((SystemPermission)99)));
        Assert.Equal("InvalidSystemPermission", Code(employee.RevokePermission((SystemPermission)99)));
    }

    [Fact]
    public void Deactivated_account_has_no_effective_access_and_cannot_receive_new_grants()
    {
        var employee = NewEmployee(SystemPermission.Administrator);

        employee.Deactivate();

        Assert.False(employee.HasPermission(SystemPermission.Employee));
        Assert.False(employee.HasPermission(SystemPermission.Administrator));
        Assert.Equal("EmployeeInactive", Code(employee.GrantPermission(SystemPermission.Payroll)));
    }

    [Fact]
    public void Reactivating_an_account_restores_its_existing_grants()
    {
        var employee = NewEmployee(SystemPermission.Payroll);
        employee.Deactivate();

        employee.Activate();

        Assert.True(employee.HasPermission(SystemPermission.Payroll));
    }

    [Fact]
    public void Job_title_never_grants_access()
    {
        var employee = NewEmployee();
        Assert.True(employee.ChangeProfile(employee.Name, employee.Email, "  Manager ").IsSuccess);

        Assert.Equal("Manager", employee.Title);
        Assert.False(employee.HasPermission(SystemPermission.DepartmentManager));
        Assert.Equal("DepartmentManagerAccessRequired", Code(_staffing.AppointManager(NewDepartment(), employee)));
    }

    [Fact]
    public void Only_employees_with_the_manager_grant_can_manage_a_department()
    {
        var department = NewDepartment();
        var manager = NewEmployee(SystemPermission.DepartmentManager);

        var result = _staffing.AppointManager(department, manager);

        Assert.True(result.IsSuccess);
        Assert.Equal(department.Id, result.Value.DepartmentId);
        Assert.Equal(manager.Id, result.Value.ManagerId);
    }

    [Fact]
    public void Only_active_employees_can_be_placed_in_a_department()
    {
        var employee = NewEmployee();
        Assert.True(_staffing.AddMember(NewDepartment(), employee).IsSuccess);

        employee.Deactivate();

        Assert.Equal("EmployeeInactive", Code(_staffing.AddMember(NewDepartment(), employee)));
    }

    [Fact]
    public void Manager_scope_ends_when_the_grant_is_revoked()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        Assert.True(DepartmentStaffingDomainService.HasManagerAccess(manager));

        manager.RevokePermission(SystemPermission.DepartmentManager);

        Assert.False(DepartmentStaffingDomainService.HasManagerAccess(manager));
    }
}
