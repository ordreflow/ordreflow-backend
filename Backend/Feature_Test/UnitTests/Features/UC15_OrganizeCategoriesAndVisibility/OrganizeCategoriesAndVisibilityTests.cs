using Domain.Aggregate;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;
using TaskStatus = Domain.ValueObjects.TaskStatus;

namespace Feature_Test.UnitTests.Features.UC15_OrganizeCategoriesAndVisibility;

// UC-15: Organize categories and visibility (#62)
public sealed class OrganizeCategoriesAndVisibilityTests
{
    private readonly WorkPlanningDomainService _planning = new();
    private static CatagoryName Name(string value = "Sub") => CatagoryName.Create(value).Value;

    [Fact]
    public void Subcategory_belongs_to_its_parent_and_is_charged_to_the_same_department()
    {
        var department = NewDepartment();
        var parent = AddCategory(department);

        var child = department.AddCatagory(NewEmployeeId(), Name(), false, Now, null, parent.Id);

        Assert.True(child.IsSuccess);
        Assert.Equal(parent.Id, child.Value.ParentId);
        Assert.Equal(department.Id, child.Value.DepartmentId);
    }

    [Fact]
    public void Subcategories_are_only_one_level_deep()
    {
        var department = NewDepartment();
        var child = AddCategory(department, parentId: AddCategory(department).Id);

        Assert.Equal("SubcategoryDepthExceeded", Code(department.AddCatagory(NewEmployeeId(), Name(), false, Now, null, child.Id)));
    }

    [Fact]
    public void Subcategory_requires_an_open_parent_in_the_same_department()
    {
        var department = NewDepartment();
        var closed = AddCategory(department);
        Assert.True(department.CloseCatagory(closed.Id, Now.AddMinutes(1)).IsSuccess);
        var foreignParent = AddCategory(NewDepartment("Sales"));

        Assert.Equal("CatagoryClosed", Code(department.AddCatagory(NewEmployeeId(), Name(), false, Now, null, closed.Id)));
        Assert.Equal("ParentCatagoryNotFound", Code(department.AddCatagory(NewEmployeeId(), Name(), false, Now, null, foreignParent.Id)));
    }

    [Fact]
    public void Category_is_visible_to_selected_departments_by_default_and_can_be_opened_to_everyone()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var category = AddCategory(department);
        Assert.Equal(CatagoryVisibility.SelectedDepartments, category.Visibility);

        var result = _planning.UpdateCatagoryVisibility(manager, department, new[] { department.Id }, category.Id,
            CatagoryVisibility.Everyone);

        Assert.True(result.IsSuccess);
        Assert.Equal(CatagoryVisibility.Everyone, category.Visibility);
        Assert.Equal("InvalidCatagoryVisibility", Code(department.SetCatagoryVisibility(category.Id, (CatagoryVisibility)99)));
    }

    [Fact]
    public void Only_a_planner_of_the_department_can_change_visibility()
    {
        var department = NewDepartment();
        var category = AddCategory(department);

        var result = _planning.UpdateCatagoryVisibility(NewEmployee(SystemPermission.DepartmentManager), department,
            Array.Empty<DepartmentId>(), category.Id, CatagoryVisibility.Everyone);

        Assert.Equal("WorkPlanningForbidden", Code(result));
        Assert.Equal(CatagoryVisibility.SelectedDepartments, category.Visibility);
    }

    [Fact]
    public void Changing_the_charged_department_moves_the_category_with_its_subcategories_and_work()
    {
        var admin = NewEmployee(SystemPermission.Administrator);
        var source = NewDepartment();
        var target = NewDepartment("Sales");
        var parent = AddCategory(source);
        var child = AddCategory(source, parentId: parent.Id);
        var task = AddTask(source, child.Id);

        var result = _planning.ChangeChargedDepartment(admin, source, target, Array.Empty<DepartmentId>(), parent.Id, timeIsRegistered: false);

        Assert.True(result.IsSuccess);
        Assert.Empty(source.Catagories);
        Assert.Equal(2, target.Catagories.Count);
        Assert.All(target.Catagories, category => Assert.Equal(target.Id, category.DepartmentId));
        Assert.Same(child, target.FindCatagoryForTask(task.Id));
    }

    [Fact]
    public void Charged_department_is_locked_once_time_is_registered()
    {
        var admin = NewEmployee(SystemPermission.Administrator);
        var source = NewDepartment();
        var category = AddCategory(source);

        var result = _planning.ChangeChargedDepartment(admin, source, NewDepartment("Sales"), Array.Empty<DepartmentId>(),
            category.Id, timeIsRegistered: true);

        Assert.Equal("ChargedDepartmentLocked", Code(result));
        Assert.Single(source.Catagories);
    }

    [Fact]
    public void Manager_must_manage_both_departments_to_move_a_category()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var source = NewDepartment();
        var target = NewDepartment("Sales");

        Assert.Equal("WorkPlanningForbidden", Code(_planning.CanChangeChargedDepartment(manager, source, target,
            new[] { source.Id }, timeIsRegistered: false)));
        Assert.True(_planning.CanChangeChargedDepartment(manager, source, target,
            new[] { source.Id, target.Id }, timeIsRegistered: false).IsSuccess);
    }

    [Fact]
    public void Subcategory_cannot_be_moved_on_its_own_and_a_category_cannot_move_to_its_own_department()
    {
        var department = NewDepartment();
        var parent = AddCategory(department);
        var child = AddCategory(department, parentId: parent.Id);

        Assert.Equal("SubcategoryChargeFixed", Code(department.TransferCatagoryTo(NewDepartment("Sales"), child.Id)));
        Assert.Equal("TargetDepartmentRequired", Code(department.TransferCatagoryTo(department, parent.Id)));
    }

    [Fact]
    public void Deactivating_a_category_keeps_its_work_unchanged_so_reactivation_restores_it()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);
        var manages = new[] { department.Id };

        Assert.True(_planning.SetCatagoryActive(manager, department, manages, category.Id, false, Now.AddMinutes(1)).IsSuccess);
        Assert.Equal(CatagoryStatus.Closed, category.Status);
        Assert.Equal(TaskStatus.Active, task.Status);

        Assert.True(_planning.SetCatagoryActive(manager, department, manages, category.Id, true, Now.AddMinutes(2)).IsSuccess);
        Assert.Equal(CatagoryStatus.Active, category.Status);
        Assert.Null(category.ClosedAt);
    }

    [Fact]
    public void Category_can_be_renamed_and_described_but_needs_a_name()
    {
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var department = NewDepartment();
        var category = AddCategory(department);
        var manages = new[] { department.Id };

        Assert.True(_planning.UpdateCatagory(manager, department, manages, category.Id, Name("Renamed"), "About").IsSuccess);
        Assert.Equal("Renamed", category.Name.Value);
        Assert.Equal("About", category.Description);
        Assert.Equal("CatagoryNameRequired", Code(_planning.UpdateCatagory(manager, department, manages, category.Id, null!, null)));
    }
}
