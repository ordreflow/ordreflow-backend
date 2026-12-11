using Application.Accounts;
using Application.Handlers;
using Application.Queries;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC05_ManageAccountsAndExplicitAccess;

// UC-05: ListEmployees, GetEmployee, ListDepartments, ListManagedEmployees, ListDepartmentOptions
public sealed class AccountQueryHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly Domain.Aggregate.Employee _admin;

    public AccountQueryHandlerTests() =>
        _admin = _accounts.Add(Employee("Admin", SystemPermission.Administrator));

    private AccountAccess Access => new(_accounts);

    [Fact]
    public async Task Administrator_lists_employees_sorted_by_name_with_their_permissions()
    {
        _accounts.Add(Employee("zoe", SystemPermission.Payroll));
        _accounts.Add(Employee("Bob"));

        var result = await new ListEmployeesHandler(Access, _accounts).HandleAsync(new ListEmployeesQuery(_admin.Id.Value));

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "Admin", "Bob", "zoe" }, result.Value.Select(employee => employee.Name));
        Assert.Equal(new[] { "Payroll", "Employee" }, result.Value[2].Permissions);
        Assert.Equal("Active", result.Value[1].Status);
    }

    [Fact]
    public async Task Only_administrators_can_list_or_read_employees()
    {
        var worker = _accounts.Add(Employee());

        Assert.Equal("AdministrationForbidden", Code(await new ListEmployeesHandler(Access, _accounts)
            .HandleAsync(new ListEmployeesQuery(worker.Id.Value))));
        Assert.Equal("AdministrationForbidden", Code(await new GetEmployeeHandler(Access, _accounts)
            .HandleAsync(new GetEmployeeQuery(worker.Id.Value, _admin.Id.Value))));
    }

    [Fact]
    public async Task Administrator_reads_one_employee()
    {
        var worker = _accounts.Add(Employee("Worker"));
        var handler = new GetEmployeeHandler(Access, _accounts);

        var found = await handler.HandleAsync(new GetEmployeeQuery(_admin.Id.Value, worker.Id.Value));
        var missing = await handler.HandleAsync(new GetEmployeeQuery(_admin.Id.Value, Guid.NewGuid()));

        Assert.Equal("Worker", found.Value.Name);
        Assert.Equal(worker.Email.Value, found.Value.Email);
        Assert.Equal("EmployeeNotFound", Code(missing));
    }

    [Fact]
    public async Task Administrator_sees_every_department_with_all_people()
    {
        var sales = _accounts.Add(Department("Sales"));
        var it = _accounts.Add(Department("IT"));
        var member = _accounts.Add(Employee("Member"));
        _accounts.AddMember(sales, member);

        var result = await new ListDepartmentsHandler(Access, _accounts).HandleAsync(new ListDepartmentsQuery(_admin.Id.Value));

        Assert.Equal(new[] { "IT", "Sales" }, result.Value.Select(department => department.Name));
        Assert.Equal("Member", Assert.Single(result.Value[1].Members).Name);
        Assert.False(result.Value[1].ManagedByMe);
    }

    [Fact]
    public async Task Manager_sees_all_members_of_a_managed_department_while_members_only_see_themselves()
    {
        var sales = _accounts.Add(Department("Sales"));
        _accounts.Add(Department("Hidden"));
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        var alice = _accounts.Add(Employee("Alice"));
        var bob = _accounts.Add(Employee("Bob"));
        _accounts.AddManager(sales, manager);
        _accounts.AddMember(sales, alice);
        _accounts.AddMember(sales, bob);
        var handler = new ListDepartmentsHandler(Access, _accounts);

        var asManager = Assert.Single((await handler.HandleAsync(new ListDepartmentsQuery(manager.Id.Value))).Value);
        var asAlice = Assert.Single((await handler.HandleAsync(new ListDepartmentsQuery(alice.Id.Value))).Value);

        Assert.True(asManager.ManagedByMe);
        Assert.Equal(new[] { "Alice", "Bob" }, asManager.Members.Select(person => person.Name));
        Assert.False(asAlice.ManagedByMe);
        Assert.Equal("Alice", Assert.Single(asAlice.Members).Name);
        Assert.Equal("Manager", Assert.Single(asAlice.Managers).Name);
    }

    [Fact]
    public async Task Manager_lists_active_members_of_managed_departments_except_themselves()
    {
        var sales = _accounts.Add(Department("Sales"));
        var other = _accounts.Add(Department("Other"));
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        var active = _accounts.Add(Employee("Active"));
        var inactive = _accounts.Add(Employee("Inactive"));
        inactive.Deactivate();
        var outsider = _accounts.Add(Employee("Outsider"));
        _accounts.AddManager(sales, manager);
        _accounts.AddMember(sales, manager);
        _accounts.AddMember(sales, active);
        _accounts.AddMember(sales, inactive);
        _accounts.AddMember(other, outsider);

        var result = await new ListManagedEmployeesHandler(Access, _accounts)
            .HandleAsync(new ListManagedEmployeesQuery(manager.Id.Value));

        Assert.Equal("Active", Assert.Single(result.Value).Name);
    }

    [Fact]
    public async Task Managed_employees_require_the_manager_grant()
    {
        var sales = _accounts.Add(Department("Sales"));
        var former = _accounts.Add(Employee("Former", SystemPermission.DepartmentManager));
        _accounts.AddManager(sales, former);
        former.RevokePermission(SystemPermission.DepartmentManager);

        var result = await new ListManagedEmployeesHandler(Access, _accounts)
            .HandleAsync(new ListManagedEmployeesQuery(former.Id.Value));

        Assert.Equal("ManagedEmployeesForbidden", Code(result));
    }

    [Fact]
    public async Task Department_options_are_for_managers_and_administrators_only()
    {
        _accounts.Add(Department("Sales"));
        _accounts.Add(Department("IT"));
        var manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        var worker = _accounts.Add(Employee());
        var handler = new ListDepartmentOptionsHandler(Access, _accounts);

        var asManager = await handler.HandleAsync(new ListDepartmentOptionsQuery(manager.Id.Value));
        var asAdmin = await handler.HandleAsync(new ListDepartmentOptionsQuery(_admin.Id.Value));
        var asWorker = await handler.HandleAsync(new ListDepartmentOptionsQuery(worker.Id.Value));

        Assert.Equal(new[] { "IT", "Sales" }, asManager.Value.Select(option => option.Name));
        Assert.Equal(2, asAdmin.Value.Count);
        Assert.Equal("DepartmentOptionsForbidden", Code(asWorker));
    }

    [Fact]
    public async Task Unknown_or_deactivated_actor_cannot_read_departments()
    {
        var inactive = _accounts.Add(Employee());
        inactive.Deactivate();
        var handler = new ListDepartmentsHandler(Access, _accounts);

        Assert.Equal("AccessForbidden", Code(await handler.HandleAsync(new ListDepartmentsQuery(Guid.NewGuid()))));
        Assert.Equal("AccessForbidden", Code(await handler.HandleAsync(new ListDepartmentsQuery(inactive.Id.Value))));
    }
}
