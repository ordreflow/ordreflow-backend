using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC17_DelegateWorkWithIndividualPlans;

// UC-17: assignments with individual plans through CreateWorkItemHandler and UpdateWorkItemHandler.
public sealed class WorkAssignmentHandlerTests
{
    private static readonly DateOnly Deadline = new(2026, 10, 16);
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryWorkPlanning _work = new();
    private readonly WorkPlanningDomainService _planning = new();
    private readonly Domain.Aggregate.Employee _manager;
    private readonly Domain.Aggregate.Department _department;
    private readonly Domain.Entities.Catagory _category;

    public WorkAssignmentHandlerTests()
    {
        _manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        _department = _work.Add(Department("Engineering"));
        _work.AddManager(_department, _manager);
        _category = Category(_department);
    }

    private CreateWorkItemHandler Create => new(new AccountAccess(_accounts), _work, _accounts, _planning, new TestClock());
    private UpdateWorkItemHandler Update => new(new AccountAccess(_accounts), _work, _accounts, _planning);

    private Domain.Aggregate.Employee Member(string name = "Member")
    {
        var employee = _accounts.Add(Employee(name));
        _work.AddMember(_department, employee);
        return employee;
    }

    [Fact]
    public async Task Work_is_delegated_with_an_individual_plan_per_assignee()
    {
        var alice = Member("Alice");
        var bob = Member("Bob");

        var result = await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value, _category.Id.Value, "Build", null,
            null, AssignmentOnly: true,
            [new(alice.Id.Value, 10m, Deadline), new(bob.Id.Value, 37.5m, Deadline.AddDays(7))]));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _work.Assignments.Count);
        Assert.All(_work.Assignments, assignment => Assert.Equal(result.Value, assignment.TaskId.Value));
        var forBob = _work.Assignments.Single(assignment => assignment.AssignedTo == bob.Id);
        Assert.Equal(37.5m, forBob.ExpectedDuration.Value);
        Assert.Equal(Deadline.AddDays(7), forBob.ExpectedDeadline.Value);
        Assert.True(Assert.Single(_category.Tasks).AssignmentOnly);
    }

    [Fact]
    public async Task Assignee_must_be_an_active_member_of_the_owning_department()
    {
        var outsider = _accounts.Add(Employee("Outsider"));
        var inactive = Member("Inactive");
        inactive.Deactivate();

        Assert.Equal("AssigneeDepartmentForbidden", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "A", null, null, false, [new(outsider.Id.Value, 1m, Deadline)]))));
        Assert.Equal("AssigneeUnavailable", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "B", null, null, false, [new(inactive.Id.Value, 1m, Deadline)]))));
        Assert.Equal("AssigneeUnavailable", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "C", null, null, false, [new(Guid.NewGuid(), 1m, Deadline)]))));
        Assert.Empty(_category.Tasks);
        Assert.Empty(_work.Assignments);
    }

    [Fact]
    public async Task Each_assignee_is_assigned_once_with_a_valid_plan()
    {
        var member = Member();

        Assert.Equal("AssigneeRequired", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "A", null, null, false, [new(Guid.Empty, 1m, Deadline)]))));
        Assert.Equal("DuplicateAssignee", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "A", null, null, false, [new(member.Id.Value, 1m, Deadline), new(member.Id.Value, 2m, Deadline)]))));
        Assert.Equal("InvalidPlannedDuration", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "A", null, null, false, [new(member.Id.Value, 0m, Deadline)]))));
        Assert.Equal("TargetDateRequired", Code(await Create.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value,
            _category.Id.Value, "A", null, null, false, [new(member.Id.Value, 1m, default)]))));
    }

    [Fact]
    public async Task Updating_work_replaces_its_assignments()
    {
        var task = WorkItem(_department, _category);
        var alice = Member("Alice");
        var bob = Member("Bob");
        _work.Assignments.Add(Domain.Entities.TaskAssignment.Create(task.Id, alice.Id,
            PlannedDuration.Create(5).Value, TargetCompletionDate.Create(Deadline).Value).Value);

        var result = await Update.HandleAsync(new UpdateWorkItemCommand(_manager.Id.Value, task.Id.Value, "Build", null, null,
            true, [new(bob.Id.Value, 8m, Deadline)]));

        Assert.True(result.IsSuccess);
        Assert.Equal(bob.Id, Assert.Single(_work.Assignments).AssignedTo);
    }

    [Fact]
    public async Task Updating_work_without_assignments_clears_them()
    {
        var task = WorkItem(_department, _category);
        _work.Assignments.Add(Domain.Entities.TaskAssignment.Create(task.Id, Member().Id,
            PlannedDuration.Create(5).Value, TargetCompletionDate.Create(Deadline).Value).Value);

        Assert.True((await Update.HandleAsync(new UpdateWorkItemCommand(_manager.Id.Value, task.Id.Value, "Build", null, null,
            false, null))).IsSuccess);

        Assert.Empty(_work.Assignments);
    }
}
