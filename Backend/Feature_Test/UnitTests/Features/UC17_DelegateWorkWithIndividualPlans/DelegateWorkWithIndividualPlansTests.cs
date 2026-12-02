using Domain.Entities;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC17_DelegateWorkWithIndividualPlans;

// UC-17: Delegate work with individual plans (#64)
public sealed class DelegateWorkWithIndividualPlansTests
{
    private readonly TimeRegistrationDomainService _registration = new();
    private static PlannedDuration Plan(decimal hours) => PlannedDuration.Create(hours).Value;
    private static TargetCompletionDate Deadline(DateOnly date) => TargetCompletionDate.Create(date).Value;

    [Fact]
    public void Each_assignee_gets_an_individual_plan_for_the_same_work()
    {
        var taskId = NewTaskId();
        var alice = NewEmployeeId();
        var bob = NewEmployeeId();

        var forAlice = TaskAssignment.Create(taskId, alice, Plan(10m), Deadline(Today.AddDays(5))).Value;
        var forBob = TaskAssignment.Create(taskId, bob, Plan(37.5m), Deadline(Today.AddDays(14))).Value;

        Assert.Equal(taskId, forAlice.TaskId);
        Assert.Equal(forAlice.TaskId, forBob.TaskId);
        Assert.Equal(alice, forAlice.AssignedTo);
        Assert.Equal(10m, forAlice.ExpectedDuration.Value);
        Assert.Equal(37.5m, forBob.ExpectedDuration.Value);
        Assert.NotEqual(forAlice.ExpectedDeadline, forBob.ExpectedDeadline);
    }

    [Fact]
    public void Assignment_requires_work_an_employee_a_plan_and_a_deadline()
    {
        var taskId = NewTaskId();
        var employee = NewEmployeeId();
        var plan = Plan(8m);
        var deadline = Deadline(Today);

        Assert.Equal("TaskAssignmentRequired", Code(TaskAssignment.Create(null!, employee, plan, deadline)));
        Assert.Equal("TaskAssignmentRequired", Code(TaskAssignment.Create(taskId, null!, plan, deadline)));
        Assert.Equal("TaskAssignmentRequired", Code(TaskAssignment.Create(taskId, employee, null!, deadline)));
        Assert.Equal("TaskAssignmentRequired", Code(TaskAssignment.Create(taskId, employee, plan, null!)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    public void Planned_duration_must_be_positive(string hours)
    {
        Assert.Equal("InvalidPlannedDuration", Code(PlannedDuration.Create(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void Plan_may_span_more_than_one_working_day()
    {
        Assert.True(PlannedDuration.Create(80m).IsSuccess);
    }

    [Fact]
    public void Deadline_is_required()
    {
        Assert.Equal("TargetDateRequired", Code(TargetCompletionDate.Create(default)));
    }

    [Fact]
    public void Once_work_is_delegated_only_its_assignees_can_register_time_on_it()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        var colleague = _registration.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1m), Text(),
            new TimeRegistrationAccess(IsInAudience: true, HasAssignments: true, IsAssigned: false), CurrentWeek, Now);
        var assignee = _registration.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1m), Text(),
            new TimeRegistrationAccess(IsInAudience: true, HasAssignments: true, IsAssigned: true), CurrentWeek, Now);

        Assert.Equal("TaskAssignmentForbidden", Code(colleague));
        Assert.True(assignee.IsSuccess);
    }

    [Fact]
    public void Work_can_be_delegated_to_an_employee_from_another_department()
    {
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id, assignmentOnly: true);

        var result = _registration.Register(NewEmployee(), department, task.Id, Date(Today), Hours(1m), Text(),
            new TimeRegistrationAccess(IsInAudience: false, HasAssignments: true, IsAssigned: true), CurrentWeek, Now);

        Assert.True(result.IsSuccess);
    }
}
