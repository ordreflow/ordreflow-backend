using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;

namespace WebApiTests.HandlerTests.UC15_OrganizeCategoriesAndVisibility;

// UC-15: UpdateCategoryHandler and the visibility and subcategory options of CreateCategoryHandler
public sealed class UpdateCategoryHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryWorkPlanning _work = new();
    private readonly WorkPlanningDomainService _planning = new();
    private readonly Domain.Aggregate.Employee _manager;
    private readonly Domain.Aggregate.Department _department;

    public UpdateCategoryHandlerTests()
    {
        _manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        _department = _work.Add(Department("Engineering"));
        _work.AddManager(_department, _manager);
    }

    private UpdateCategoryHandler Update => new(new AccountAccess(_accounts), _accounts, _work, _planning);
    private CreateCategoryHandler Create => new(new AccountAccess(_accounts), _accounts, _work, _planning, new TestClock());

    [Fact]
    public async Task Name_and_description_are_updated()
    {
        var category = Category(_department);

        var result = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "Renamed", " About "));

        Assert.True(result.IsSuccess);
        Assert.Equal("Renamed", category.Name.Value);
        Assert.Equal("About", category.Description);
    }

    [Fact]
    public async Task Category_is_opened_to_everyone_and_back_to_selected_departments()
    {
        var category = Category(_department);
        var sales = _work.Add(Department("Sales"));

        Assert.True((await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            Visibility: "Everyone"))).IsSuccess);
        Assert.Equal(CatagoryVisibility.Everyone, category.Visibility);

        Assert.True((await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            Visibility: "SelectedDepartments", VisibleDepartmentIds: [sales.Id.Value, sales.Id.Value]))).IsSuccess);
        Assert.Equal(CatagoryVisibility.SelectedDepartments, category.Visibility);
        Assert.Equal(sales.Id, Assert.Single(_work.VisibleDepartments).DepartmentId);
    }

    [Fact]
    public async Task Visibility_input_is_validated()
    {
        var category = Category(_department);
        var sales = _work.Add(Department("Sales"));

        Assert.Equal("VisibilityRequired", Code(await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value,
            category.Id.Value, "X", null, VisibleDepartmentIds: [sales.Id.Value]))));
        Assert.Equal("VisibleDepartmentsNotAllowed", Code(await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value,
            category.Id.Value, "X", null, Visibility: "Everyone", VisibleDepartmentIds: [sales.Id.Value]))));
        Assert.Equal("VisibleDepartmentNotFound", Code(await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value,
            category.Id.Value, "X", null, Visibility: "SelectedDepartments", VisibleDepartmentIds: [Guid.NewGuid()]))));
        Assert.Empty(_work.VisibleDepartments);
    }

    [Fact]
    public async Task Charged_department_moves_when_the_manager_plans_in_both_and_no_time_is_registered()
    {
        var category = Category(_department);
        var sales = _work.Add(Department("Sales"));
        _work.AddManager(sales, _manager);

        var result = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            DepartmentId: sales.Id.Value));

        Assert.True(result.IsSuccess);
        Assert.Empty(_department.Catagories);
        Assert.Same(category, Assert.Single(sales.Catagories));
    }

    [Fact]
    public async Task Charged_department_is_locked_once_time_is_registered()
    {
        var category = Category(_department);
        var sales = _work.Add(Department("Sales"));
        _work.AddManager(sales, _manager);
        _work.CategoriesWithTime.Add(category.Id);

        var result = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            DepartmentId: sales.Id.Value));

        Assert.Equal("ChargedDepartmentLocked", Code(result));
        Assert.Single(_department.Catagories);
    }

    [Fact]
    public async Task Moving_needs_an_existing_target_that_the_manager_also_manages()
    {
        var category = Category(_department);
        var sales = _work.Add(Department("Sales"));

        Assert.Equal("DepartmentNotFound", Code(await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value,
            category.Id.Value, "X", null, DepartmentId: Guid.NewGuid()))));
        Assert.Equal("WorkPlanningForbidden", Code(await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value,
            category.Id.Value, "X", null, DepartmentId: sales.Id.Value))));
    }

    [Fact]
    public async Task Existing_reviewers_and_assignees_must_belong_to_the_new_department()
    {
        var category = Category(_department);
        var task = WorkItem(_department, category);
        var sales = _work.Add(Department("Sales"));
        _work.AddManager(sales, _manager);
        var reviewer = _accounts.Add(Employee("Reviewer"));
        _work.Reviewers.Add(Domain.Entities.CatagoryReviewer.Create(reviewer.Id, category.Id).Value);

        var withReviewer = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            DepartmentId: sales.Id.Value));
        Assert.Equal("ReviewerDepartmentForbidden", Code(withReviewer));

        _work.Reviewers.Clear();
        _work.Assignments.Add(Domain.Entities.TaskAssignment.Create(task.Id, reviewer.Id,
            PlannedDuration.Create(4).Value, TargetCompletionDate.Create(new DateOnly(2026, 10, 9)).Value).Value);
        var withAssignee = await Update.HandleAsync(new UpdateCategoryCommand(_manager.Id.Value, category.Id.Value, "X", null,
            DepartmentId: sales.Id.Value));
        Assert.Equal("AssigneeDepartmentForbidden", Code(withAssignee));
        Assert.Single(_department.Catagories);
    }

    [Fact]
    public async Task Subcategory_is_created_under_a_top_level_category()
    {
        var parent = Category(_department);

        var result = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "Child",
            false, null, ParentId: parent.Id.Value));

        Assert.True(result.IsSuccess);
        Assert.Equal(parent.Id, _department.Catagories.Single(item => item.Id.Value == result.Value).ParentId);
    }

    [Fact]
    public async Task Category_is_created_visible_to_selected_departments()
    {
        var sales = _work.Add(Department("Sales"));

        var result = await Create.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "Shared",
            false, null, Visibility: "selecteddepartments", VisibleDepartmentIds: [sales.Id.Value]));

        Assert.True(result.IsSuccess);
        var link = Assert.Single(_work.VisibleDepartments);
        Assert.Equal(result.Value, link.CatagoryId.Value);
        Assert.Equal(sales.Id, link.DepartmentId);
    }

    [Fact]
    public async Task Unknown_category_is_not_found()
    {
        Assert.Equal("CategoryNotFound", Code(await Update.HandleAsync(
            new UpdateCategoryCommand(_manager.Id.Value, Guid.NewGuid(), "X", null))));
    }
}
