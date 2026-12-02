using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;
using TaskStatus = Domain.ValueObjects.TaskStatus;

namespace Feature_Test.UnitTests.Features.UC08_CreateWorkUnderPermittedCategory;

// UC-08: Create work under a permitted category (#55)
public sealed class CreateWorkUnderPermittedCategoryTests
{
    private readonly WorkPlanningDomainService _planning = new();

    private static CatagoryName CategoryName(string value = "Customer project") => CatagoryName.Create(value).Value;
    private static TaskName WorkName(string value = "Implementation") => TaskName.Create(value).Value;
    private static DepartmentId[] Manages(Department department) => new[] { department.Id };

    [Fact]
    public void Manager_creates_a_category_and_work_in_a_managed_department()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();

        var category = _planning.CreateCatagory(manager, department, Manages(department), CategoryName(), false, "Desc", Now);
        Assert.True(category.IsSuccess);
        var work = _planning.CreateWork(manager, department, Manages(department), category.Value.Id, WorkName(),
            "Build it", WorkItemKind.Project, assignmentOnly: true, Now);

        Assert.True(work.IsSuccess);
        Assert.Equal(manager.Id, category.Value.CreatedBy);
        Assert.Equal(department.Id, category.Value.DepartmentId);
        Assert.Equal(CatagoryStatus.Active, category.Value.Status);
        Assert.Equal(TaskStatus.Active, work.Value.Status);
        Assert.Equal(WorkItemKind.Project, work.Value.Kind);
        Assert.True(work.Value.AssignmentOnly);
        Assert.Equal(category.Value.Id, work.Value.CatagoryId);
    }

    [Fact]
    public void Manager_cannot_plan_work_in_a_department_they_do_not_manage()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var other = NewDepartment("Sales");

        var result = _planning.CreateCatagory(manager, other, Manages(NewDepartment()), CategoryName(), false, null, Now);

        Assert.Equal("WorkPlanningForbidden", Code(result));
        Assert.Empty(other.Catagories);
    }

    [Fact]
    public void Administrator_may_plan_in_any_department()
    {
        var admin = NewEmployee(SystemPermission.Administrator);

        Assert.True(_planning.CanPlanIn(admin, NewDepartment(), Array.Empty<DepartmentId>()).IsSuccess);
    }

    [Fact]
    public void Manager_link_without_the_manager_grant_is_not_enough()
    {
        var department = NewDepartment();
        var formerManager = NewEmployee(SystemPermission.DepartmentManager);
        formerManager.RevokePermission(SystemPermission.DepartmentManager);
        var deactivatedManager = NewEmployee(SystemPermission.DepartmentManager);
        deactivatedManager.Deactivate();

        Assert.Equal("WorkPlanningForbidden", Code(_planning.CanPlanIn(formerManager, department, Manages(department))));
        Assert.Equal("WorkPlanningForbidden", Code(_planning.CanPlanIn(deactivatedManager, department, Manages(department))));
        Assert.Equal("WorkPlanningForbidden", Code(_planning.CanPlanIn(NewEmployee(), department, Manages(department))));
    }

    [Fact]
    public void Work_cannot_be_added_to_a_closed_or_unknown_category()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var category = AddCategory(department);
        Assert.True(department.CloseCatagory(category.Id, Now.AddMinutes(1)).IsSuccess);

        var inClosed = _planning.CreateWork(manager, department, Manages(department), category.Id, WorkName(), null,
            WorkItemKind.Task, false, Now.AddMinutes(2));
        var inUnknown = _planning.CreateWork(manager, department, Manages(department), CatagoryId.Create(Guid.NewGuid()).Value,
            WorkName(), null, WorkItemKind.Task, false, Now.AddMinutes(2));

        Assert.Equal("CatagoryClosed", Code(inClosed));
        Assert.Equal("CatagoryNotFound", Code(inUnknown));
    }

    [Fact]
    public void Work_requires_a_valid_kind_and_utc_creation_time()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var category = AddCategory(department);

        Assert.Equal("InvalidWorkItemKind", Code(_planning.CreateWork(manager, department, Manages(department), category.Id,
            WorkName(), null, (WorkItemKind)99, false, Now)));
        Assert.Equal("CreatedAtUtcRequired", Code(_planning.CreateWork(manager, department, Manages(department), category.Id,
            WorkName(), null, WorkItemKind.Task, false, DateTime.SpecifyKind(Now, DateTimeKind.Local))));
    }

    [Theory]
    [InlineData("", "TaskNameRequired")]
    [InlineData("   ", "TaskNameRequired")]
    public void Work_name_is_required(string name, string expectedCode)
    {
        Assert.Equal(expectedCode, Code(TaskName.Create(name)));
    }

    [Fact]
    public void Names_longer_than_200_characters_are_rejected()
    {
        Assert.Equal("TaskNameTooLong", Code(TaskName.Create(new string('x', 201))));
        Assert.Equal("CatagoryNameTooLong", Code(CatagoryName.Create(new string('x', 201))));
    }

    [Fact]
    public void Manager_updates_work_details_and_can_deactivate_and_reactivate_it()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var task = AddTask(department, AddCategory(department).Id);

        Assert.True(_planning.UpdateWork(manager, department, Manages(department), task.Id, WorkName("Renamed"), "New",
            WorkItemKind.Ticket, true).IsSuccess);
        Assert.Equal("Renamed", task.Name.Value);
        Assert.Equal(WorkItemKind.Ticket, task.Kind);

        Assert.True(_planning.SetWorkActive(manager, department, Manages(department), task.Id, false, Now.AddMinutes(1)).IsSuccess);
        Assert.Equal(TaskStatus.Closed, task.Status);
        Assert.True(_planning.SetWorkActive(manager, department, Manages(department), task.Id, true, Now.AddMinutes(2)).IsSuccess);
        Assert.Equal(TaskStatus.Active, task.Status);
        Assert.Null(task.ClosedAt);
    }
}
