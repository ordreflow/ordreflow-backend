using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC01_RegisterTimeOnAccessibleWork;

// UC-01: Register time on accessible work (#48)
public sealed class RegisterTimeOnAccessibleWorkTests
{
    private readonly TimeRegistrationDomainService _service = new();
    private static readonly TimeRegistrationAccess InAudience = new(IsInAudience: true, HasAssignments: false, IsAssigned: false);

    [Fact]
    public void Active_employee_registers_time_on_open_work_and_entry_is_submitted_for_review()
    {
        var employee = NewEmployee();
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);

        var result = _service.Register(employee, department, task.Id, Date(Today), Hours(7.5m), Text("Coding"),
            InAudience, CurrentWeek, Now);

        Assert.True(result.IsSuccess);
        var entry = result.Value;
        Assert.Equal(employee.Id, entry.EmployeeId);
        Assert.Equal(1, entry.Revision);
        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
        Assert.Equal(task.Id, entry.CurrentTaskId);
        Assert.Equal(7.5m, entry.CurrentDuration!.Value);
        Assert.Equal(employee.Id, Assert.Single(entry.Audits).ActorId);
    }

    [Fact]
    public void Deactivated_employee_cannot_register_time()
    {
        var employee = NewEmployee();
        employee.Deactivate();
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var result = _service.Register(employee, department, task.Id, Date(Today), Hours(1), Text(), InAudience, CurrentWeek, Now);

        Assert.Equal("EmployeeAccessForbidden", Code(result));
    }

    [Fact]
    public void Time_cannot_be_registered_on_a_closed_task_or_in_a_closed_category()
    {
        var employee = NewEmployee();
        var department = NewDepartment();
        var category = AddCategory(department);
        var closedTask = AddTask(department, category.Id);
        Assert.True(department.CloseTask(category.Id, closedTask.Id, Now.AddMinutes(1)).IsSuccess);

        var onClosedTask = _service.Register(employee, department, closedTask.Id, Date(Today), Hours(1), Text(),
            InAudience, CurrentWeek, Now.AddMinutes(2));
        Assert.Equal("TaskClosed", Code(onClosedTask));

        var openTask = AddTask(department, category.Id);
        Assert.True(department.CloseCatagory(category.Id, Now.AddMinutes(3)).IsSuccess);
        var inClosedCategory = _service.Register(employee, department, openTask.Id, Date(Today), Hours(1), Text(),
            InAudience, CurrentWeek, Now.AddMinutes(4));
        Assert.Equal("CatagoryClosed", Code(inClosedCategory));
    }

    [Fact]
    public void Task_from_another_department_is_not_found()
    {
        var department = NewDepartment();
        AddTask(department, AddCategory(department).Id);

        var result = _service.Register(NewEmployee(), department, NewTaskId(), Date(Today), Hours(1), Text(),
            InAudience, CurrentWeek, Now);

        Assert.Equal("TaskNotFound", Code(result));
    }

    [Fact]
    public void Employee_outside_the_audience_and_not_assigned_cannot_register()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1), Text(),
            new TimeRegistrationAccess(false, false, false), CurrentWeek, Now);

        Assert.Equal("DepartmentWorkForbidden", Code(result));
    }

    [Fact]
    public void Assignee_outside_the_audience_can_register_on_a_shared_category()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1), Text(),
            new TimeRegistrationAccess(false, true, true), CurrentWeek, Now);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Internal_only_category_requires_being_in_the_audience_even_for_assignees()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department, internalOnly: true).Id);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1), Text(),
            new TimeRegistrationAccess(false, true, true), CurrentWeek, Now);

        Assert.Equal("CatagoryAccessForbidden", Code(result));
    }

    [Theory]
    [InlineData(true, false)]  // assignment-only work without any assignees yet
    [InlineData(false, true)]  // ordinary work that has been assigned to someone else
    public void Assigned_work_is_only_available_to_its_assignees(bool assignmentOnly, bool hasAssignments)
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id, assignmentOnly);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1), Text(),
            new TimeRegistrationAccess(true, hasAssignments, false), CurrentWeek, Now);

        Assert.Equal("TaskAssignmentForbidden", Code(result));
    }

    [Fact]
    public void Work_date_outside_the_permitted_period_is_rejected()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today.AddDays(-1)), Hours(1), Text(),
            InAudience, CurrentWeek, Now);

        Assert.Equal("WorkDateNotPermitted", Code(result));
    }

    [Fact]
    public void Registration_timestamp_must_be_utc()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var result = _service.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1), Text(),
            InAudience, CurrentWeek, DateTime.SpecifyKind(Now, DateTimeKind.Local));

        Assert.Equal("AuditTimeUtcRequired", Code(result));
    }

    [Theory]
    [InlineData("0.25")]
    [InlineData("7.5")]
    [InlineData("7.4")]
    [InlineData("3.7")]
    [InlineData("24")]
    public void Duration_accepts_quarter_hours_and_standard_day_lengths(string hours)
    {
        Assert.True(Duration.Create(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture)).IsSuccess);
    }

    [Theory]
    [InlineData("0", "InvalidDuration")]
    [InlineData("-1", "InvalidDuration")]
    [InlineData("24.25", "InvalidDuration")]
    [InlineData("1.1", "InvalidDurationIncrement")]
    public void Duration_rejects_empty_too_long_or_uneven_values(string hours, string expectedCode)
    {
        var result = Duration.Create(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expectedCode, Code(result));
    }

    [Fact]
    public void Description_longer_than_1000_characters_is_rejected()
    {
        Assert.Equal("DescriptionTooLong", Code(TimeEntryDescription.Create(new string('x', 1001))));
        Assert.Equal(string.Empty, TimeEntryDescription.Create(null).Value.Value);
    }
}
