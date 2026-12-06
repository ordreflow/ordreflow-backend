using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Application.Interfaces;
using Application.Queries;
using Domain.Aggregate;
using Domain.Interfaces;
using Domain.Services;
using Domain.ValueObjects;
using WebApiTests.Shared.Fakes;
using Task = System.Threading.Tasks.Task;

namespace WebApiTests.HandlerTests.UC20_SetCompanyRegistrationPeriod;

// UC-20 (FR-25, SEC-03, OTH-01): setting the company period and locking right after its last day.
public sealed class RegistrationPeriodHandlerTests
{
    // UTC+1, like Danish winter time.
    private static readonly TimeZoneInfo Company =
        TimeZoneInfo.CreateCustomTimeZone("TestCompany", TimeSpan.FromHours(1), "TestCompany", "TestCompany");

    private readonly InMemoryAccounts _accounts = new();
    private readonly PeriodStore _periods = new();
    private readonly TestClock _clock = new(new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero));

    private Employee NewEmployee(params SystemPermission[] permissions)
    {
        var employee = Employee.Create("Person", $"{Guid.NewGuid():N}@test.invalid", DateTime.UtcNow).Value;
        foreach (var permission in permissions)
            Assert.True(employee.GrantPermission(permission).IsSuccess);
        return _accounts.Add(employee);
    }

    private SetRegistrationPeriodHandler Setter() => new(new AccountAccess(_accounts), _periods, _clock, Company);
    private GetRegistrationPeriodHandler Getter() => new(new AccountAccess(_accounts), _periods, _clock, Company);

    [Theory]
    [InlineData("Daily", null, "Daily", "2026-12-06", "2026-12-06")]
    [InlineData("weekly", null, "Weekly", "2026-11-30", "2026-12-06")]
    [InlineData("Monthly", null, "Monthly", "2026-12-01", "2026-12-31")]
    [InlineData("CustomMonthly", 18, "CustomMonthly", "2026-11-19", "2026-12-18")]
    public async Task Administrator_sets_each_interval_and_sees_the_open_dates(
        string interval, int? cutoff, string expected, string from, string through)
    {
        var admin = NewEmployee(SystemPermission.Administrator);

        var result = await Setter().HandleAsync(new SetRegistrationPeriodCommand(admin.Id.Value, interval, cutoff));

        Assert.True(result.IsSuccess);
        Assert.Equal((true, expected, cutoff), (result.Value.Configured, result.Value.Interval, result.Value.CutoffDay));
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(through)), (result.Value.OpenFrom!.Value, result.Value.OpenThrough!.Value));
        Assert.Equal("TestCompany", result.Value.TimeZone);
        Assert.Equal(admin.Id, Assert.Single(_periods.Saved).AdminId);
    }

    [Theory]
    [InlineData("Yearly", null, "InvalidInterval")]
    [InlineData("1", null, "InvalidInterval")]
    [InlineData("", null, "InvalidInterval")]
    [InlineData("CustomMonthly", null, "InvalidDayInMonth")]
    [InlineData("CustomMonthly", 0, "InvalidDayInMonth")]
    [InlineData("CustomMonthly", 29, "InvalidDayInMonth")]
    [InlineData("Weekly", 10, "InvalidDayInMonth")]
    public async Task Invalid_settings_are_rejected_and_not_saved(string interval, int? cutoff, string code)
    {
        var admin = NewEmployee(SystemPermission.Administrator);

        var result = await Setter().HandleAsync(new SetRegistrationPeriodCommand(admin.Id.Value, interval, cutoff));

        Assert.Equal(code, Assert.Single(result.Errors).Code);
        Assert.Empty(_periods.Saved);
    }

    [Theory]
    [InlineData(SystemPermission.DepartmentManager)]
    [InlineData(SystemPermission.Payroll)]
    [InlineData(SystemPermission.CatagoryReviewer)]
    public async Task Only_an_active_administrator_can_change_the_period(SystemPermission permission)
    {
        var other = NewEmployee(permission);
        var formerAdmin = NewEmployee(SystemPermission.Administrator);
        formerAdmin.Deactivate();

        var byOther = await Setter().HandleAsync(new SetRegistrationPeriodCommand(other.Id.Value, "Daily", null));
        var byFormerAdmin = await Setter().HandleAsync(new SetRegistrationPeriodCommand(formerAdmin.Id.Value, "Daily", null));

        Assert.Equal("AdministrationForbidden", Assert.Single(byOther.Errors).Code);
        Assert.Equal("AdministrationForbidden", Assert.Single(byFormerAdmin.Errors).Code);
        Assert.Empty(_periods.Saved);
    }

    [Fact]
    public async Task Without_a_setting_no_work_date_is_open()
    {
        var employee = NewEmployee();

        var result = await Getter().HandleAsync(new GetRegistrationPeriodQuery(employee.Id.Value));

        Assert.False(result.Value.Configured);
        Assert.Null(result.Value.OpenFrom);
        Assert.Equal(new DateOnly(2026, 12, 6), result.Value.Today);
    }

    [Fact]
    public async Task The_newest_setting_applies_and_earlier_ones_are_kept()
    {
        var admin = NewEmployee(SystemPermission.Administrator);
        await Setter().HandleAsync(new SetRegistrationPeriodCommand(admin.Id.Value, "Monthly", null));
        _clock.Now = _clock.Now.AddMinutes(1);
        await Setter().HandleAsync(new SetRegistrationPeriodCommand(admin.Id.Value, "Daily", null));

        var current = await Getter().HandleAsync(new GetRegistrationPeriodQuery(admin.Id.Value));

        Assert.Equal("Daily", current.Value.Interval);
        Assert.Equal(2, _periods.Saved.Count);
    }

    // FR-25/OTH-01: Sunday 6 December ends at 23:00 UTC in a UTC+1 company. The week locks right then.
    [Theory]
    [InlineData("2026-12-06T22:59:00Z", "2026-12-06", true)]
    [InlineData("2026-12-06T23:00:00Z", "2026-12-07", false)]
    public async Task Weekly_period_locks_right_after_sunday_in_the_company_time_zone(string utcNow, string today, bool sundayOpen)
    {
        var admin = NewEmployee(SystemPermission.Administrator);
        await Setter().HandleAsync(new SetRegistrationPeriodCommand(admin.Id.Value, "Weekly", null));
        _clock.Now = DateTimeOffset.Parse(utcNow);
        var worker = NewEmployee();
        var work = new OneTaskRegistration();
        var create = new CreateTimeEntryHandler(_accounts, work, _periods, _clock, Company, new TimeRegistrationDomainService());

        var period = await Getter().HandleAsync(new GetRegistrationPeriodQuery(worker.Id.Value));
        var sunday = await create.HandleAsync(new CreateTimeEntryCommand(worker.Id.Value, work.TaskId.Value,
            new DateTime(2026, 12, 6), 1m, null));

        Assert.Equal(DateOnly.Parse(today), period.Value.Today);
        Assert.Equal(sundayOpen, period.Value.OpenThrough == new DateOnly(2026, 12, 6));
        Assert.Equal(sundayOpen, sunday.IsSuccess);
        if (!sundayOpen) Assert.Equal("WorkDateNotPermitted", Assert.Single(sunday.Errors).Code);
    }

    private sealed class PeriodStore : IRegistrationPeriodModeRepository, IRegistrationPeriodWriter
    {
        public List<RegistrationPeriodMode> Saved { get; } = new();

        public Task AddAsync(RegistrationPeriodMode mode, CancellationToken ct = default)
        {
            Saved.Add(mode);
            return Task.CompletedTask;
        }

        public Task<RegistrationPeriodMode?> GetCurrentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Saved.LastOrDefault());
    }

    // One general task in a category visible to everyone.
    private sealed class OneTaskRegistration : ITimeRegistrationRepository
    {
        private readonly Department _department = Department.Create(DepartmentName.Create("Service").Value).Value;

        public OneTaskRegistration()
        {
            var category = _department.AddCatagory(EmployeeId.Create(Guid.NewGuid()).Value,
                CatagoryName.Create("General").Value, false, DateTime.UtcNow).Value;
            TaskId = _department.AddTask(category.Id, TaskName.Create("Work").Value, DateTime.UtcNow).Value.Id;
        }

        public TaskId TaskId { get; }

        public Task<Department?> GetDepartmentForTaskAsync(TaskId taskId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Department?>(_department);

        public Task<bool> IsDepartmentMemberAsync(EmployeeId employeeId, DepartmentId departmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<bool> IsCatagoryVisibleToAsync(EmployeeId employeeId, CatagoryId catagoryId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<TaskAssignmentAccess> GetAssignmentAccessAsync(TaskId taskId, EmployeeId employeeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskAssignmentAccess(false, false));

        public Task AddAsync(TimeEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
