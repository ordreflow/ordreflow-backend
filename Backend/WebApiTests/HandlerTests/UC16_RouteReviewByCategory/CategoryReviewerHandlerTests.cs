using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC16_RouteReviewByCategory;

// UC-16: reviewers are routed per category through CreateCategoryHandler and UpdateCategoryHandler.
public sealed class CategoryReviewerHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryWorkPlanning _work = new();
    private readonly WorkPlanningDomainService _planning = new();
    private readonly Domain.Aggregate.Employee _manager;
    private readonly Domain.Aggregate.Department _department;

    public CategoryReviewerHandlerTests()
    {
        _manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        _department = _work.Add(Department("Engineering"));
        _work.AddManager(_department, _manager);
    }

    private CreateCategoryHandler Create => new(new AccountAccess(_accounts), _accounts, _work, _planning, new TestClock());
    private UpdateCategoryHandler Update => new(new AccountAccess(_accounts), _accounts, _work, _planning);

    private Domain.Aggregate.Employee Member(string name = "Member")
    {
        var employee = _accounts.Add(Employee(name));
        _work.AddMember(_department, employee);
        return employee;
    }

    [Fact]
    public async Task Department_member_becomes_reviewer_of_the_category_and_gets_the_reviewer_permission()
    {
        var member = Member();

        var result = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "Design",
            false, null, ReviewerIds: [member.Id.Value, member.Id.Value]));

        Assert.True(result.IsSuccess);
        var link = Assert.Single(_work.Reviewers);
        Assert.Equal(member.Id, link.EmployeeId);
        Assert.Equal(result.Value, link.CatagoryId.Value);
        Assert.True(member.CanReviewTimeEntries());
    }

    [Fact]
    public async Task Manager_of_the_department_can_review_its_categories()
    {
        var result = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "Design",
            false, null, ReviewerIds: [_manager.Id.Value]));

        Assert.True(result.IsSuccess);
        Assert.Equal(_manager.Id, Assert.Single(_work.Reviewers).EmployeeId);
    }

    [Fact]
    public async Task Reviewer_must_be_an_active_employee_of_the_department()
    {
        var outsider = _accounts.Add(Employee("Outsider"));
        var inactive = Member("Inactive");
        inactive.Deactivate();

        var foreign = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "A",
            false, null, ReviewerIds: [outsider.Id.Value]));
        var deactivated = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "B",
            false, null, ReviewerIds: [inactive.Id.Value]));
        var unknown = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "C",
            false, null, ReviewerIds: [Guid.NewGuid()]));

        Assert.Equal("ReviewerDepartmentForbidden", Code(foreign));
        Assert.Equal("ReviewerUnavailable", Code(deactivated));
        Assert.Equal("ReviewerUnavailable", Code(unknown));
        Assert.Empty(_department.Catagories);
        Assert.False(outsider.HasPermission(SystemPermission.CatagoryReviewer));
    }

    [Fact]
    public async Task Updating_with_a_reviewer_list_replaces_the_reviewers()
    {
        var category = Category(_department);
        var first = Member("First");
        var second = Member("Second");
        _work.Reviewers.Add(Domain.Entities.CatagoryReviewer.Create(first.Id, category.Id).Value);

        var result = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            ReviewerIds: [second.Id.Value]));

        Assert.True(result.IsSuccess);
        Assert.Equal(second.Id, Assert.Single(_work.Reviewers).EmployeeId);
    }

    [Fact]
    public async Task Updating_without_a_reviewer_list_keeps_the_reviewers()
    {
        var category = Category(_department);
        var reviewer = Member();
        _work.Reviewers.Add(Domain.Entities.CatagoryReviewer.Create(reviewer.Id, category.Id).Value);

        Assert.True((await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null))).IsSuccess);

        Assert.Equal(reviewer.Id, Assert.Single(_work.Reviewers).EmployeeId);
    }

    [Fact]
    public async Task Empty_reviewer_list_removes_all_reviewers()
    {
        var category = Category(_department);
        _work.Reviewers.Add(Domain.Entities.CatagoryReviewer.Create(Member().Id, category.Id).Value);

        Assert.True((await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            ReviewerIds: []))).IsSuccess);

        Assert.Empty(_work.Reviewers);
    }
}
