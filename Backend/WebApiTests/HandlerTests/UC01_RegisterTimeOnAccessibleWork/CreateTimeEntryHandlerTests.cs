using Application.Commands;
using Application.Handlers;
using Domain.Aggregate;
using Domain.Interfaces;
using Domain.ValueObjects;
using Domain.Services;
using Catagory = Domain.Entities.Catagory;
using WorkTask = Domain.Entities.Task;
using TaskStatus = Domain.ValueObjects.TaskStatus;

namespace WebApiTests.HandlerTests.UC01_RegisterTimeOnAccessibleWork;

public sealed class CreateTimeEntryHandlerTests
{
    [Fact]
    public async Task Draft_creation_uses_registration_validation_and_records_draft()
    {
        var employee = Employee();
        var work = Work();
        var handler = Handler(employee, work);
        var command = Command(employee.Id, work.WorkItem.Id) with { Status = "Draft" };

        var invalid = await handler.HandleAsync(command with { Hours = 0 });
        Assert.True(invalid.IsFailure);
        Assert.Null(work.Added);
        var result = await handler.HandleAsync(command);
        Assert.True(result.IsSuccess);
        Assert.Equal(TimeEntryStatus.Draft, Assert.Single(work.Added!.Audits).Status);
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("1")]
    [InlineData("")]
    public async Task Creation_rejects_unsupported_status(string status)
    {
        var employee = Employee();
        var work = Work();
        var result = await Handler(employee, work).HandleAsync(Command(employee.Id, work.WorkItem.Id) with { Status = status });
        Assert.Equal("InvalidTimeEntryStatus", Assert.Single(result.Errors).Code);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Missing_employee_permission_stops_before_work_lookups()
    {
        var employee = Domain.Aggregate.Employee.Create("Worker", "worker@test.invalid", DateTime.UtcNow).Value;
        Assert.True(employee.RevokePermission(SystemPermission.Employee).IsSuccess);
        var work = Work();
        var handler = Handler(employee, work);

        var result = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id));

        Assert.Equal("EmployeeAccessForbidden", Assert.Single(result.Errors).Code);
        Assert.Equal(0, work.DepartmentLookups);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Unknown_task_is_not_registered_in_an_unrelated_department()
    {
        var employee = Employee();
        var work = Work();

        var result = await Handler(employee, work).HandleAsync(
            Command(employee.Id, TaskId.Create(Guid.NewGuid()).Value));

        Assert.Equal("TaskNotFound", Assert.Single(result.Errors).Code);
        Assert.Equal(1, work.DepartmentLookups);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Active_employee_creates_ready_entry_with_initial_utc_audit_on_general_task()
    {
        var employee = Employee();
        var work = Work();
        var handler = Handler(employee, work);

        var result = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id) with { Comment = null });

        Assert.True(result.IsSuccess);
        var entry = Assert.IsType<TimeEntry>(work.Added);
        Assert.Equal(employee.Id, entry.EmployeeId);
        Assert.Equal(1, entry.Revision);
        var audit = Assert.Single(entry.Audits);
        Assert.Equal(entry.Id, audit.TimeEntryId);
        Assert.Equal(employee.Id, audit.ActorId);
        Assert.Equal(work.WorkItem.Id, audit.TaskId);
        Assert.Equal(new DateOnly(2026, 11, 14), audit.WorkDate.Value);
        Assert.Equal(2.5m, audit.Duration.Value);
        Assert.Equal(string.Empty, audit.Description.Value);
        Assert.Equal(TimeEntryStatus.ReadyForApproval, audit.Status);
        Assert.Equal(DateTimeKind.Utc, audit.AuditTime.Kind);
        Assert.Equal(1, work.MembershipLookups);
    }

    [Fact]
    public async Task Internal_category_requires_membership_even_for_assigned_employee()
    {
        var employee = Employee();
        var work = Work(internalOnly: true);
        work.IsDepartmentMember = false;
        work.Assignment = new TaskAssignmentAccess(true, true);
        var handler = Handler(employee, work);

        var denied = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id));
        Assert.Equal("CatagoryAccessForbidden", Assert.Single(denied.Errors).Code);
        Assert.Null(work.Added);

        work.IsDepartmentMember = true;
        var allowed = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id));
        Assert.True(allowed.IsSuccess);
        Assert.NotNull(work.Added);
    }

    [Fact]
    public async Task Assigned_task_rejects_nonassignees_but_accepts_an_assignee()
    {
        var employee = Employee();
        var work = Work();
        work.Assignment = new TaskAssignmentAccess(true, false);
        var handler = Handler(employee, work);

        var denied = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id));
        Assert.Equal("TaskAssignmentForbidden", Assert.Single(denied.Errors).Code);
        Assert.Null(work.Added);

        work.Assignment = new TaskAssignmentAccess(true, true);
        Assert.True((await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id))).IsSuccess);
        Assert.NotNull(work.Added);
    }

    [Theory]
    [InlineData(true, "CatagoryClosed")]
    [InlineData(false, "TaskClosed")]
    public async Task Closed_work_is_not_registerable(bool closeCategory, string expectedError)
    {
        var employee = Employee();
        var work = Work();
        if (closeCategory)
            Assert.True(work.Department.CloseCatagory(work.Catagory.Id, DateTime.UtcNow.AddMinutes(1)).IsSuccess);
        else
            Assert.True(work.Department.CloseTask(work.Catagory.Id, work.WorkItem.Id, DateTime.UtcNow.AddMinutes(1)).IsSuccess);

        var result = await Handler(employee, work).HandleAsync(Command(employee.Id, work.WorkItem.Id));

        Assert.Equal(expectedError, Assert.Single(result.Errors).Code);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Invalid_duration_is_rejected_before_work_lookups()
    {
        var employee = Employee();
        var work = Work();

        var result = await Handler(employee, work).HandleAsync(Command(employee.Id, work.WorkItem.Id) with { Hours = 25 });

        Assert.Equal("InvalidDuration", Assert.Single(result.Errors).Code);
        Assert.Equal(0, work.DepartmentLookups);
    }

    [Fact]
    public async Task Non_quarter_duration_is_rejected_before_work_lookups()
    {
        var employee = Employee();
        var work = Work();

        var result = await Handler(employee, work).HandleAsync(
            Command(employee.Id, work.WorkItem.Id) with { Hours = 7.41m });

        Assert.Equal("InvalidDurationIncrement", Assert.Single(result.Errors).Code);
        Assert.Equal(0, work.DepartmentLookups);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Full_and_half_day_exceptions_are_recorded_without_rounding()
    {
        var employee = Employee();
        var work = Work();
        var handler = Handler(employee, work);

        foreach (var hours in new[] { 7.4m, 3.7m })
        {
            var result = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id) with { Hours = hours });

            Assert.True(result.IsSuccess);
            Assert.Equal(hours, work.Added!.GetCurrentAudit()!.Duration.Value);
        }
    }

    [Fact]
    public async Task Registration_outside_the_open_period_is_not_added()
    {
        var employee = Employee();
        var work = Work();

        var result = await Handler(employee, work).HandleAsync(
            Command(employee.Id, work.WorkItem.Id) with { Date = new DateTime(2026, 11, 8) });

        Assert.Equal("WorkDateNotPermitted", Assert.Single(result.Errors).Code);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Missing_period_configuration_does_not_allow_registration()
    {
        var employee = Employee();
        var work = Work();
        var handler = new CreateTimeEntryHandler(new FakeEmployeeRepository(employee), work,
            new FakePeriodRepository(null), new FixedTimeProvider(), TimeZoneInfo.Utc, new TimeRegistrationDomainService());

        var result = await handler.HandleAsync(Command(employee.Id, work.WorkItem.Id));

        Assert.Equal("RegistrationPeriodNotConfigured", Assert.Single(result.Errors).Code);
        Assert.Null(work.Added);
    }

    [Fact]
    public async Task Registration_period_uses_company_local_date_and_audit_keeps_utc()
    {
        var employee = Employee();
        var work = Work();
        var period = RegistrationPeriodMode.Create(employee.Id, RegistrationInterval.Daily, null).Value;
        var zone = TimeZoneInfo.CreateCustomTimeZone("TestCompany", TimeSpan.FromHours(2), "TestCompany", "TestCompany");
        var instant = new DateTimeOffset(2026, 11, 14, 23, 30, 0, TimeSpan.Zero);
        var handler = new CreateTimeEntryHandler(new FakeEmployeeRepository(employee), work,
            new FakePeriodRepository(period), new FixedTimeProvider(instant), zone, new TimeRegistrationDomainService());

        var result = await handler.HandleAsync(
            Command(employee.Id, work.WorkItem.Id) with { Date = new DateTime(2026, 11, 15) });

        Assert.True(result.IsSuccess);
        Assert.Equal(instant.UtcDateTime, work.Added!.GetCurrentAudit()!.AuditTime);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Newly_registered_entry_can_be_reviewed_without_a_submit_step(bool approve)
    {
        var employee = Employee();
        var work = Work();
        Assert.True((await Handler(employee, work).HandleAsync(Command(employee.Id, work.WorkItem.Id))).IsSuccess);
        var entry = work.Added!;
        var reviewer = EmployeeId.Create(Guid.NewGuid()).Value;
        var reviewedAt = entry.GetCurrentAudit()!.AuditTime.AddMinutes(1);

        var decision = approve
            ? entry.Approve(reviewer, reviewedAt, allowSelfReview: false)
            : entry.Reject(reviewer, "Please correct", reviewedAt, allowSelfReview: false);

        Assert.True(decision.IsSuccess);
        Assert.Equal(approve ? TimeEntryStatus.Approved : TimeEntryStatus.Rejected, entry.CurrentStatus);
        Assert.Equal(approve ? null : "Please correct", entry.CurrentRejectionReason?.Value);
        Assert.Equal(2, entry.Revision);
        Assert.Single(entry.Reviews);
    }

    private static CreateTimeEntryHandler Handler(Employee employee, FakeRegistrationRepository work) =>
        new(new FakeEmployeeRepository(employee), work,
            new FakePeriodRepository(RegistrationPeriodMode.Create(employee.Id, RegistrationInterval.Weekly, null).Value),
            new FixedTimeProvider(), TimeZoneInfo.Utc, new TimeRegistrationDomainService());

    private static CreateTimeEntryCommand Command(EmployeeId employeeId, TaskId taskId) =>
        new(employeeId.Value, taskId.Value, new DateTime(2026, 11, 14), 2.5m, "Work");

    private static Employee Employee() =>
        Domain.Aggregate.Employee.Create("Worker", $"{Guid.NewGuid():N}@test.invalid", DateTime.UtcNow).Value;

    private static FakeRegistrationRepository Work(bool internalOnly = false)
    {
        var department = Department.Create(DepartmentName.Create("Department").Value).Value;
        var category = department.AddCatagory(EmployeeId.Create(Guid.NewGuid()).Value,
            CatagoryName.Create("Category").Value, internalOnly, DateTime.UtcNow).Value;
        var task = department.AddTask(category.Id, TaskName.Create("Task").Value, DateTime.UtcNow).Value;
        return new FakeRegistrationRepository(department, task, category);
    }

    private sealed class FixedTimeProvider(DateTimeOffset? instant = null) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            instant ?? new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakePeriodRepository(RegistrationPeriodMode? mode) : IRegistrationPeriodModeRepository
    {
        public Task<RegistrationPeriodMode?> GetCurrentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(mode);
    }

    private sealed class FakeEmployeeRepository(Employee employee) : IEmployeeAccessRepository
    {
        public Task<Employee?> GetWithAccessesAsync(EmployeeId employeeId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Employee?>(employee.Id == employeeId ? employee : null);
    }

    private sealed class FakeRegistrationRepository : ITimeRegistrationRepository
    {
        public WorkTask WorkItem { get; }
        public Catagory Catagory { get; }
        public Department Department { get; }

        public FakeRegistrationRepository(Department department, WorkTask task, Catagory catagory)
        {
            WorkItem = task;
            Catagory = catagory;
            Department = department;
        }
        public TaskAssignmentAccess Assignment { get; set; }
        public bool IsDepartmentMember { get; set; } = true;
        public int DepartmentLookups { get; private set; }
        public int MembershipLookups { get; private set; }
        public TimeEntry? Added { get; private set; }

        public Task<Department?> GetDepartmentForTaskAsync(TaskId taskId, CancellationToken cancellationToken = default)
        {
            DepartmentLookups++;
            return Task.FromResult<Department?>(taskId == WorkItem.Id ? Department : null);
        }

        public Task<bool> IsDepartmentMemberAsync(
            EmployeeId employeeId, DepartmentId departmentId, CancellationToken cancellationToken = default)
        {
            MembershipLookups++;
            return Task.FromResult(IsDepartmentMember);
        }

        public Task<bool> IsCatagoryVisibleToAsync(
            EmployeeId employeeId, CatagoryId catagoryId, CancellationToken cancellationToken = default)
        {
            MembershipLookups++;
            return Task.FromResult(IsDepartmentMember);
        }

        public Task<TaskAssignmentAccess> GetAssignmentAccessAsync(
            TaskId taskId, EmployeeId employeeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Assignment);

        public Task AddAsync(TimeEntry entry, CancellationToken cancellationToken = default)
        {
            Added = entry;
            return Task.CompletedTask;
        }
    }
}
