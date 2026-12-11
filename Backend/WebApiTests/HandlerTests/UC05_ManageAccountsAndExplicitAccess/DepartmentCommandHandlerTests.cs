using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC05_ManageAccountsAndExplicitAccess;

// UC-05: CreateDepartment, Add/RemoveDepartmentEmployee, Appoint/RemoveDepartmentManager
public sealed class DepartmentCommandHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly DepartmentStaffingDomainService _staffing = new();
    private readonly Domain.Aggregate.Employee _admin;

    public DepartmentCommandHandlerTests() =>
        _admin = _accounts.Add(Employee("Admin", SystemPermission.Administrator));

    private AccountAccess Access => new(_accounts);

    [Fact]
    public async Task Administrator_creates_a_department_with_a_unique_name()
    {
        var handler = new CreateDepartmentHandler(Access, _accounts);

        var created = await handler.HandleAsync(new CreateDepartmentCommand(_admin.Id.Value, " Sales "));
        var duplicate = await handler.HandleAsync(new CreateDepartmentCommand(_admin.Id.Value, "sales"));

        Assert.True(created.IsSuccess);
        Assert.Equal("Sales", Assert.Single(_accounts.Departments).Name.Value);
        Assert.Equal(created.Value, _accounts.Departments[0].Id.Value);
        Assert.Equal("DepartmentNameTaken", Code(duplicate));
    }

    [Fact]
    public async Task Department_needs_a_name_and_an_administrator()
    {
        var worker = _accounts.Add(Employee());
        var handler = new CreateDepartmentHandler(Access, _accounts);

        Assert.Equal("DepartmentNameRequired", Code(await handler.HandleAsync(new CreateDepartmentCommand(_admin.Id.Value, " "))));
        Assert.Equal("AdministrationForbidden", Code(await handler.HandleAsync(new CreateDepartmentCommand(worker.Id.Value, "Sales"))));
        Assert.Empty(_accounts.Departments);
    }

    [Fact]
    public async Task Adding_a_member_is_idempotent()
    {
        var department = _accounts.Add(Department());
        var employee = _accounts.Add(Employee());
        var handler = new AddDepartmentEmployeeHandler(Access, _accounts, _staffing);
        var command = new AddDepartmentEmployeeCommand(_admin.Id.Value, department.Id.Value, employee.Id.Value);

        Assert.True((await handler.HandleAsync(command)).IsSuccess);
        Assert.True((await handler.HandleAsync(command)).IsSuccess);

        var link = Assert.Single(_accounts.Memberships);
        Assert.Equal(department.Id, link.DepartmentId);
        Assert.Equal(employee.Id, link.EmployeeId);
    }

    [Fact]
    public async Task Inactive_employee_cannot_be_added()
    {
        var department = _accounts.Add(Department());
        var employee = _accounts.Add(Employee());
        employee.Deactivate();

        var result = await new AddDepartmentEmployeeHandler(Access, _accounts, _staffing)
            .HandleAsync(new AddDepartmentEmployeeCommand(_admin.Id.Value, department.Id.Value, employee.Id.Value));

        Assert.Equal("EmployeeInactive", Code(result));
        Assert.Empty(_accounts.Memberships);
    }

    [Fact]
    public async Task Links_need_an_existing_department_and_employee()
    {
        var department = _accounts.Add(Department());
        var handler = new AddDepartmentEmployeeHandler(Access, _accounts, _staffing);

        Assert.Equal("DepartmentNotFound", Code(await handler.HandleAsync(
            new AddDepartmentEmployeeCommand(_admin.Id.Value, Guid.NewGuid(), _admin.Id.Value))));
        Assert.Equal("EmployeeNotFound", Code(await handler.HandleAsync(
            new AddDepartmentEmployeeCommand(_admin.Id.Value, department.Id.Value, Guid.NewGuid()))));
        Assert.Equal("EmployeeIdEmpty", Code(await handler.HandleAsync(
            new AddDepartmentEmployeeCommand(_admin.Id.Value, department.Id.Value, Guid.Empty))));
    }

    [Fact]
    public async Task Removing_a_member_requires_an_existing_membership()
    {
        var department = _accounts.Add(Department());
        var employee = _accounts.Add(Employee());
        _accounts.AddMember(department, employee);
        var handler = new RemoveDepartmentEmployeeHandler(Access, _accounts);
        var command = new RemoveDepartmentEmployeeCommand(_admin.Id.Value, department.Id.Value, employee.Id.Value);

        Assert.True((await handler.HandleAsync(command)).IsSuccess);
        Assert.Empty(_accounts.Memberships);
        Assert.Equal("DepartmentMembershipNotFound", Code(await handler.HandleAsync(command)));
    }

    [Fact]
    public async Task Manager_appointment_requires_the_manager_grant_and_is_idempotent()
    {
        var department = _accounts.Add(Department());
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        var titled = _accounts.Add(Employee("Titled"));
        titled.ChangeProfile(titled.Name, titled.Email, "Manager");
        var handler = new AppointDepartmentManagerHandler(Access, _accounts, _staffing);
        var command = new AppointDepartmentManagerCommand(_admin.Id.Value, department.Id.Value, manager.Id.Value);

        Assert.True((await handler.HandleAsync(command)).IsSuccess);
        Assert.True((await handler.HandleAsync(command)).IsSuccess);
        Assert.Equal("DepartmentManagerAccessRequired", Code(await handler.HandleAsync(
            new AppointDepartmentManagerCommand(_admin.Id.Value, department.Id.Value, titled.Id.Value))));

        Assert.Equal(manager.Id, Assert.Single(_accounts.Managements).ManagerId);
    }

    [Fact]
    public async Task Removing_a_manager_requires_an_existing_management()
    {
        var department = _accounts.Add(Department());
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        _accounts.AddManager(department, manager);
        var handler = new RemoveDepartmentManagerHandler(Access, _accounts);
        var command = new RemoveDepartmentManagerCommand(_admin.Id.Value, department.Id.Value, manager.Id.Value);

        Assert.True((await handler.HandleAsync(command)).IsSuccess);
        Assert.Empty(_accounts.Managements);
        Assert.Equal("DepartmentManagementNotFound", Code(await handler.HandleAsync(command)));
    }

    [Fact]
    public async Task Non_administrator_cannot_change_department_links()
    {
        var department = _accounts.Add(Department());
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        var employee = _accounts.Add(Employee());

        var result = await new AddDepartmentEmployeeHandler(Access, _accounts, _staffing)
            .HandleAsync(new AddDepartmentEmployeeCommand(manager.Id.Value, department.Id.Value, employee.Id.Value));

        Assert.Equal("AdministrationForbidden", Code(result));
    }
}
