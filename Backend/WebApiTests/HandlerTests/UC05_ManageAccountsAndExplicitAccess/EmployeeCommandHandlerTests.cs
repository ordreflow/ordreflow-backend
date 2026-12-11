using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Core.Tools.OperationResult;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC05_ManageAccountsAndExplicitAccess;

// UC-05: CreateEmployee, UpdateEmployeeProfile, SetEmployeePermissions, SetEmployeePassword, Deactivate/ActivateEmployee
public sealed class EmployeeCommandHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly StubProvisioner _provisioner = new();
    private readonly Domain.Aggregate.Employee _admin;

    public EmployeeCommandHandlerTests() =>
        _admin = _accounts.Add(Employee("Admin", SystemPermission.Administrator));

    private AccountAccess Access => new(_accounts);

    // ---- CreateEmployeeHandler ----

    [Fact]
    public async Task Administrator_creates_an_employee_with_a_login_and_the_requested_access()
    {
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(_admin.Id.Value, " Casey ", "Casey@Example.com",
            "Passw0rd!", " Lead ", ["Payroll", "payroll"]));

        Assert.True(result.IsSuccess);
        var created = _accounts.Employees[EmployeeId.Create(result.Value).Value];
        Assert.Equal("Casey", created.Name.Value);
        Assert.Equal("casey@example.com", created.Email.Value);
        Assert.Equal("Lead", created.Title);
        Assert.True(created.HasPermission(SystemPermission.Employee));
        Assert.True(created.HasPermission(SystemPermission.Payroll));
        Assert.Equal((result.Value, "casey@example.com", "Passw0rd!"), Assert.Single(_provisioner.Created));
    }

    [Fact]
    public async Task Non_administrator_cannot_create_employees()
    {
        var actor = _accounts.Add(Employee("Worker"));
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(actor.Id.Value, "Casey", "casey@example.com", "pw", null, null));

        Assert.Equal("AdministrationForbidden", Code(result));
        Assert.Empty(_provisioner.Created);
    }

    [Theory]
    [InlineData("Casey", "casey@example.com", " ", null, "PasswordRequired")]
    [InlineData("", "casey@example.com", "pw", null, "PersonNameEmpty")]
    [InlineData("Casey", "nope", "pw", null, "EmailInvalid")]
    [InlineData("Casey", "casey@example.com", "pw", "Wizard", "InvalidSystemPermission")]
    [InlineData("Casey", "casey@example.com", "pw", "3", "InvalidSystemPermission")]
    public async Task Invalid_input_is_rejected_before_anything_is_saved(string name, string email, string password,
        string? permission, string expectedCode)
    {
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(_admin.Id.Value, name, email, password, null,
            permission is null ? null : [permission]));

        Assert.Equal(expectedCode, Code(result));
        Assert.Single(_accounts.Employees);
    }

    [Fact]
    public async Task Title_longer_than_100_characters_is_rejected()
    {
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(_admin.Id.Value, "Casey", "casey@example.com",
            "pw", new string('x', 101), null));

        Assert.Equal("TitleTooLong", Code(result));
    }

    [Fact]
    public async Task Email_can_only_be_used_once()
    {
        _accounts.Add(Domain.Aggregate.Employee.Create("Existing", "taken@example.com", Now).Value);
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(_admin.Id.Value, "Casey", " TAKEN@example.com ", "pw", null, null));

        Assert.Equal("EmailAlreadyInUse", Code(result));
    }

    [Fact]
    public async Task Login_provisioning_failure_is_returned()
    {
        _provisioner.NextResult = Result.Failure(new Error("PasswordTooWeak", "Weak"));
        var handler = new CreateEmployeeHandler(Access, _accounts, _provisioner, new TestClock());

        var result = await handler.HandleAsync(new CreateEmployeeCommand(_admin.Id.Value, "Casey", "casey@example.com", "pw", null, null));

        Assert.Equal("PasswordTooWeak", Code(result));
    }

    // ---- UpdateEmployeeProfileHandler ----

    [Fact]
    public async Task Administrator_changes_name_and_title_but_not_email()
    {
        var target = _accounts.Add(Employee("Old Name"));
        var email = target.Email;

        var result = await new UpdateEmployeeProfileHandler(Access, _accounts)
            .HandleAsync(new UpdateEmployeeProfileCommand(_admin.Id.Value, target.Id.Value, " New Name ", " Manager "));

        Assert.True(result.IsSuccess);
        Assert.Equal("New Name", target.Name.Value);
        Assert.Equal("Manager", target.Title);
        Assert.Equal(email, target.Email);
        Assert.False(target.HasPermission(SystemPermission.DepartmentManager));
    }

    [Fact]
    public async Task Blank_title_clears_it()
    {
        var target = _accounts.Add(Employee());
        target.ChangeProfile(target.Name, target.Email, "Lead");

        await new UpdateEmployeeProfileHandler(Access, _accounts)
            .HandleAsync(new UpdateEmployeeProfileCommand(_admin.Id.Value, target.Id.Value, "Name", "  "));

        Assert.Null(target.Title);
    }

    [Fact]
    public async Task Updating_an_unknown_employee_is_not_found()
    {
        var result = await new UpdateEmployeeProfileHandler(Access, _accounts)
            .HandleAsync(new UpdateEmployeeProfileCommand(_admin.Id.Value, Guid.NewGuid(), "Name", null));

        Assert.Equal("EmployeeNotFound", Code(result));
    }

    // ---- SetEmployeePermissionsHandler ----

    [Fact]
    public async Task Permissions_are_replaced_with_the_requested_set()
    {
        var target = _accounts.Add(Employee("Worker", SystemPermission.Payroll));

        var result = await new SetEmployeePermissionsHandler(Access, _accounts)
            .HandleAsync(new SetEmployeePermissionsCommand(_admin.Id.Value, target.Id.Value, ["Employee", "DepartmentManager"]));

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { SystemPermission.DepartmentManager, SystemPermission.Employee },
            target.Accesses.Select(access => access.Permission).OrderBy(permission => permission));
    }

    [Theory]
    [InlineData("Employee")]
    [InlineData("Administrator")]
    public async Task Administrator_cannot_remove_their_own_administration(string onlyPermission)
    {
        var result = await new SetEmployeePermissionsHandler(Access, _accounts)
            .HandleAsync(new SetEmployeePermissionsCommand(_admin.Id.Value, _admin.Id.Value, [onlyPermission]));

        Assert.Equal("SelfAdministrationRemovalForbidden", Code(result));
        Assert.True(_admin.HasPermission(SystemPermission.Administrator));
    }

    [Fact]
    public async Task Unknown_permission_name_is_rejected()
    {
        var target = _accounts.Add(Employee());

        var result = await new SetEmployeePermissionsHandler(Access, _accounts)
            .HandleAsync(new SetEmployeePermissionsCommand(_admin.Id.Value, target.Id.Value, ["Superuser"]));

        Assert.Equal("InvalidSystemPermission", Code(result));
    }

    // ---- SetEmployeePasswordHandler ----

    [Fact]
    public async Task Administrator_sets_a_new_password()
    {
        var target = _accounts.Add(Employee());

        var result = await new SetEmployeePasswordHandler(Access, _accounts, _provisioner)
            .HandleAsync(new SetEmployeePasswordCommand(_admin.Id.Value, target.Id.Value, "N3w-Passw0rd!"));

        Assert.True(result.IsSuccess);
        Assert.Equal((target.Id.Value, "N3w-Passw0rd!"), Assert.Single(_provisioner.PasswordsSet));
    }

    [Fact]
    public async Task Blank_password_or_unknown_employee_is_rejected()
    {
        var handler = new SetEmployeePasswordHandler(Access, _accounts, _provisioner);

        Assert.Equal("PasswordRequired", Code(await handler.HandleAsync(new SetEmployeePasswordCommand(_admin.Id.Value, _admin.Id.Value, " "))));
        Assert.Equal("EmployeeNotFound", Code(await handler.HandleAsync(new SetEmployeePasswordCommand(_admin.Id.Value, Guid.NewGuid(), "pw"))));
        Assert.Empty(_provisioner.PasswordsSet);
    }

    // ---- DeactivateEmployeeHandler / ActivateEmployeeHandler ----

    [Fact]
    public async Task Employee_is_deactivated_and_reactivated()
    {
        var target = _accounts.Add(Employee());

        Assert.True((await new DeactivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new DeactivateEmployeeCommand(_admin.Id.Value, target.Id.Value))).IsSuccess);
        Assert.Equal(EmployeeStatus.Deactivated, target.Status);

        Assert.True((await new ActivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new ActivateEmployeeCommand(_admin.Id.Value, target.Id.Value))).IsSuccess);
        Assert.Equal(EmployeeStatus.Active, target.Status);
    }

    [Fact]
    public async Task Administrator_cannot_deactivate_themselves()
    {
        var result = await new DeactivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new DeactivateEmployeeCommand(_admin.Id.Value, _admin.Id.Value));

        Assert.Equal("SelfDeactivationForbidden", Code(result));
        Assert.Equal(EmployeeStatus.Active, _admin.Status);
    }

    [Fact]
    public async Task Status_changes_that_change_nothing_are_rejected()
    {
        var active = _accounts.Add(Employee());
        var inactive = _accounts.Add(Employee());
        inactive.Deactivate();

        Assert.Equal("EmployeeAlreadyActive", Code(await new ActivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new ActivateEmployeeCommand(_admin.Id.Value, active.Id.Value))));
        Assert.Equal("EmployeeAlreadyDeactivated", Code(await new DeactivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new DeactivateEmployeeCommand(_admin.Id.Value, inactive.Id.Value))));
    }

    [Fact]
    public async Task Deactivated_administrator_loses_administration()
    {
        _admin.Deactivate();
        var target = _accounts.Add(Employee());

        var result = await new DeactivateEmployeeHandler(Access, _accounts)
            .HandleAsync(new DeactivateEmployeeCommand(_admin.Id.Value, target.Id.Value));

        Assert.Equal("AdministrationForbidden", Code(result));
    }
}
