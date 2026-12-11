using Application.Accounts;
using Application.Commands;
using Application.Handlers;
using Application.Queries;
using Domain.Services;
using Domain.ValueObjects;
using static WebApiTests.Shared.Fakes.TestData;
using TaskStatus = Domain.ValueObjects.TaskStatus;

namespace WebApiTests.HandlerTests.UC08_CreateWorkUnderPermittedCategory;

// UC-08: CreateCategory, CreateWorkItem, UpdateWorkItem, SetCategoryActive, SetWorkItemActive, ListPlannableCategories
public sealed class WorkPlanningHandlerTests
{
    private readonly InMemoryAccounts _accounts = new();
    private readonly InMemoryWorkPlanning _work = new();
    private readonly WorkPlanningDomainService _planning = new();
    private readonly TestClock _clock = new();
    private readonly Domain.Aggregate.Employee _manager;
    private readonly Domain.Aggregate.Department _department;

    public WorkPlanningHandlerTests()
    {
        _manager = _accounts.Add(Employee("Manager", SystemPermission.DepartmentManager));
        _department = _work.Add(Department("Engineering"));
        _work.AddManager(_department, _manager);
    }

    private AccountAccess Access => new(_accounts);
    private CreateCategoryHandler CreateCategory => new(Access, _accounts, _work, _planning, _clock);
    private CreateWorkItemHandler CreateWork => new(Access, _work, _accounts, _planning, _clock);

    // ---- CreateCategoryHandler ----

    [Fact]
    public async Task Manager_creates_a_category_in_a_managed_department()
    {
        var result = await CreateCategory.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value,
            " Customer A ", InternalOnly: true, " About "));

        Assert.True(result.IsSuccess);
        var category = Assert.Single(_department.Catagories);
        Assert.Equal(result.Value, category.Id.Value);
        Assert.Equal("Customer A", category.Name.Value);
        Assert.Equal("About", category.Description);
        Assert.True(category.InternalOnly);
        Assert.Equal(_clock.Now.UtcDateTime, category.CreatedAt);
    }

    [Fact]
    public async Task Manager_of_another_department_or_a_plain_employee_is_forbidden()
    {
        var other = _work.Add(Department("Sales"));
        var worker = _accounts.Add(Employee());

        var foreign = await CreateCategory.HandleAsync(new CreateCategoryCommand(_manager.Id.Value, other.Id.Value, "X", false, null));
        var plain = await CreateCategory.HandleAsync(new CreateCategoryCommand(worker.Id.Value, _department.Id.Value, "X", false, null));
        var unknown = await CreateCategory.HandleAsync(new CreateCategoryCommand(Guid.NewGuid(), _department.Id.Value, "X", false, null));

        Assert.Equal("WorkPlanningForbidden", Code(foreign));
        Assert.Equal("WorkPlanningForbidden", Code(plain));
        Assert.Equal("WorkPlanningForbidden", Code(unknown));
        Assert.Empty(other.Catagories);
    }

    [Fact]
    public async Task Administrator_plans_in_any_department()
    {
        var admin = _accounts.Add(Employee("Admin", SystemPermission.Administrator));

        var result = await CreateCategory.HandleAsync(new CreateCategoryCommand(admin.Id.Value, _department.Id.Value, "X", false, null));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Category_input_is_validated()
    {
        Assert.Equal("CatagoryNameRequired", Code(await CreateCategory.HandleAsync(
            new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, " ", false, null))));
        Assert.Equal("DescriptionTooLong", Code(await CreateCategory.HandleAsync(
            new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "X", false, new string('x', 1001)))));
        Assert.Equal("DepartmentNotFound", Code(await CreateCategory.HandleAsync(
            new CreateCategoryCommand(_manager.Id.Value, Guid.NewGuid(), "X", false, null))));
        Assert.Equal("InvalidCatagoryVisibility", Code(await CreateCategory.HandleAsync(
            new CreateCategoryCommand(_manager.Id.Value, _department.Id.Value, "X", false, null, Visibility: "2"))));
    }

    // ---- CreateWorkItemHandler ----

    [Fact]
    public async Task Manager_creates_work_in_a_category()
    {
        var category = Category(_department);

        var result = await CreateWork.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value, category.Id.Value,
            " Build ", " Details ", "project", AssignmentOnly: false));

        Assert.True(result.IsSuccess);
        var task = Assert.Single(category.Tasks);
        Assert.Equal(result.Value, task.Id.Value);
        Assert.Equal("Build", task.Name.Value);
        Assert.Equal("Details", task.Description);
        Assert.Equal(WorkItemKind.Project, task.Kind);
    }

    [Fact]
    public async Task Missing_kind_means_task_and_numbers_are_not_kinds()
    {
        var category = Category(_department);

        var defaulted = await CreateWork.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value, category.Id.Value, "A", null, null, false));
        var numeric = await CreateWork.HandleAsync(new CreateWorkItemCommand(_manager.Id.Value, category.Id.Value, "B", null, "2", false));

        Assert.True(defaulted.IsSuccess);
        Assert.Equal(WorkItemKind.Task, Assert.Single(category.Tasks).Kind);
        Assert.Equal("InvalidWorkItemKind", Code(numeric));
    }

    [Fact]
    public async Task Work_needs_an_existing_open_category_in_a_managed_department()
    {
        var closed = Category(_department);
        _department.CloseCatagory(closed.Id, Now.AddMinutes(1));
        var foreign = Category(_work.Add(Department("Sales")));

        Assert.Equal("CategoryNotFound", Code(await CreateWork.HandleAsync(
            new CreateWorkItemCommand(_manager.Id.Value, Guid.NewGuid(), "A", null, null, false))));
        Assert.Equal("CatagoryClosed", Code(await CreateWork.HandleAsync(
            new CreateWorkItemCommand(_manager.Id.Value, closed.Id.Value, "A", null, null, false))));
        Assert.Equal("WorkPlanningForbidden", Code(await CreateWork.HandleAsync(
            new CreateWorkItemCommand(_manager.Id.Value, foreign.Id.Value, "A", null, null, false))));
    }

    // ---- UpdateWorkItemHandler ----

    [Fact]
    public async Task Manager_updates_work_details()
    {
        var category = Category(_department);
        var task = WorkItem(_department, category);

        var result = await new UpdateWorkItemHandler(Access, _work, _accounts, _planning).HandleAsync(
            new UpdateWorkItemCommand(_manager.Id.Value, task.Id.Value, "Renamed", "New", "Ticket", true, null));

        Assert.True(result.IsSuccess);
        Assert.Equal("Renamed", task.Name.Value);
        Assert.Equal(WorkItemKind.Ticket, task.Kind);
        Assert.True(task.AssignmentOnly);
    }

    [Fact]
    public async Task Updating_unknown_work_is_not_found()
    {
        var result = await new UpdateWorkItemHandler(Access, _work, _accounts, _planning).HandleAsync(
            new UpdateWorkItemCommand(_manager.Id.Value, Guid.NewGuid(), "Renamed", null, null, false, null));

        Assert.Equal("WorkItemNotFound", Code(result));
    }

    // ---- SetCategoryActiveHandler / SetWorkItemActiveHandler ----

    [Fact]
    public async Task Category_is_deactivated_and_reactivated()
    {
        var category = Category(_department);
        var handler = new SetCategoryActiveHandler(Access, _work, _planning, _clock);

        Assert.True((await handler.HandleAsync(new SetCategoryActiveCommand(_manager.Id.Value, category.Id.Value, false))).IsSuccess);
        Assert.Equal(CatagoryStatus.Closed, category.Status);
        Assert.Equal(_clock.Now.UtcDateTime, category.ClosedAt);

        Assert.True((await handler.HandleAsync(new SetCategoryActiveCommand(_manager.Id.Value, category.Id.Value, true))).IsSuccess);
        Assert.Equal(CatagoryStatus.Active, category.Status);
    }

    [Fact]
    public async Task Work_item_is_deactivated_and_reactivated()
    {
        var task = WorkItem(_department, Category(_department));
        var handler = new SetWorkItemActiveHandler(Access, _work, _planning, _clock);

        Assert.True((await handler.HandleAsync(new SetWorkItemActiveCommand(_manager.Id.Value, task.Id.Value, false))).IsSuccess);
        Assert.Equal(TaskStatus.Closed, task.Status);
        Assert.True((await handler.HandleAsync(new SetWorkItemActiveCommand(_manager.Id.Value, task.Id.Value, true))).IsSuccess);
        Assert.Equal(TaskStatus.Active, task.Status);
    }

    [Fact]
    public async Task Activation_changes_require_planning_access_and_existing_targets()
    {
        var worker = _accounts.Add(Employee());
        var category = Category(_department);

        Assert.Equal("WorkPlanningForbidden", Code(await new SetCategoryActiveHandler(Access, _work, _planning, _clock)
            .HandleAsync(new SetCategoryActiveCommand(worker.Id.Value, category.Id.Value, false))));
        Assert.Equal("CategoryNotFound", Code(await new SetCategoryActiveHandler(Access, _work, _planning, _clock)
            .HandleAsync(new SetCategoryActiveCommand(_manager.Id.Value, Guid.NewGuid(), false))));
        Assert.Equal("WorkItemNotFound", Code(await new SetWorkItemActiveHandler(Access, _work, _planning, _clock)
            .HandleAsync(new SetWorkItemActiveCommand(_manager.Id.Value, Guid.NewGuid(), false))));
        Assert.Equal(CatagoryStatus.Active, category.Status);
    }

    // ---- ListPlannableCategoriesHandler ----

    [Fact]
    public async Task Manager_lists_only_categories_of_managed_departments()
    {
        Category(_department, "Beta");
        Category(_department, "alpha");
        Category(_work.Add(Department("Sales")), "Hidden");

        var result = await new ListPlannableCategoriesHandler(Access, _work)
            .HandleAsync(new ListPlannableCategoriesQuery(_manager.Id.Value));

        Assert.Equal(new[] { "alpha", "Beta" }, result.Value.Select(category => category.Name));
        Assert.All(result.Value, category => Assert.Equal("Engineering", category.DepartmentName));
    }

    [Fact]
    public async Task Administrator_lists_every_category_and_plain_employees_are_forbidden()
    {
        var admin = _accounts.Add(Employee("Admin", SystemPermission.Administrator));
        var worker = _accounts.Add(Employee());
        Category(_department);
        Category(_work.Add(Department("Sales")));
        var handler = new ListPlannableCategoriesHandler(Access, _work);

        Assert.Equal(2, (await handler.HandleAsync(new ListPlannableCategoriesQuery(admin.Id.Value))).Value.Count);
        Assert.Equal("WorkPlanningForbidden", Code(await handler.HandleAsync(new ListPlannableCategoriesQuery(worker.Id.Value))));
    }

    [Fact]
    public async Task Listed_categories_show_work_reviewers_visibility_and_charge_lock()
    {
        var parent = Category(_department, "Parent");
        var child = Category(_department, "Child", parent);
        var task = WorkItem(_department, child);
        var reviewer = Employee("Reviewer");
        _work.Reviewers.Add(Domain.Entities.CatagoryReviewer.Create(reviewer.Id, parent.Id).Value);
        _work.CategoriesWithTime.Add(child.Id);

        var result = await new ListPlannableCategoriesHandler(Access, _work)
            .HandleAsync(new ListPlannableCategoriesQuery(_manager.Id.Value));

        var listedChild = result.Value.Single(category => category.Name == "Child");
        var listedParent = result.Value.Single(category => category.Name == "Parent");
        Assert.Equal(task.Id.Value, Assert.Single(listedChild.WorkItems).Id);
        Assert.Equal(parent.Id.Value, listedChild.ParentId);
        Assert.Equal(reviewer.Id.Value, Assert.Single(listedParent.ReviewerIds!));
        Assert.True(listedParent.ChargedDepartmentLocked);
        Assert.True(listedChild.ChargedDepartmentLocked);
    }
}
