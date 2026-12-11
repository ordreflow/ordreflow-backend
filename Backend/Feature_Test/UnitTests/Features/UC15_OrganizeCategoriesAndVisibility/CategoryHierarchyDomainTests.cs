using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Entities;
using Domain.Services;
using Domain.ValueObjects;

namespace Feature_Test.UnitTests.Features.UC15_OrganizeCategoriesAndVisibility;

// UC-15 (FR-19, SEC-02, SEC-08): subcategories, visibility and the charged department of a category.
public sealed class CategoryHierarchyDomainTests
{
    private static readonly EmployeeId Creator = EmployeeId.Create(Guid.NewGuid()).Value;
    private readonly WorkPlanningDomainService _planning = new();

    private static Department NewDepartment(string name = "Service") =>
        Department.Create(DepartmentName.Create(name).Value).Value;

    private static Employee NewEmployee(params SystemPermission[] permissions)
    {
        var employee = Employee.Create("Morgan Manager", $"morgan-{Guid.NewGuid():N}@test.invalid", DateTime.UtcNow).Value;
        foreach (var permission in permissions)
            Assert.True(employee.GrantPermission(permission).IsSuccess);
        return employee;
    }

    private static Result<Catagory> Add(Department department, string name, CatagoryId? parent = null,
        CatagoryVisibility visibility = CatagoryVisibility.SelectedDepartments) =>
        department.AddCatagory(Creator, CatagoryName.Create(name).Value, false, DateTime.UtcNow, null, parent, visibility);

    [Fact]
    public void A_category_is_top_level_and_limited_to_selected_departments_by_default()
    {
        var category = NewDepartment().AddCatagory(Creator, CatagoryName.Create("Customers").Value, false, DateTime.UtcNow).Value;

        Assert.Null(category.ParentId);
        Assert.Equal(CatagoryVisibility.SelectedDepartments, category.Visibility);
    }

    [Fact]
    public void A_subcategory_is_charged_to_the_department_of_its_parent()
    {
        var department = NewDepartment();
        var parent = Add(department, "Customers").Value;

        var child = Add(department, "Installations", parent.Id, CatagoryVisibility.Everyone).Value;

        Assert.Equal(parent.Id, child.ParentId);
        Assert.Equal(department.Id, child.DepartmentId);
        Assert.Equal(CatagoryVisibility.Everyone, child.Visibility);
        Assert.Equal(2, department.Catagories.Count);
    }

    [Fact]
    public void A_subcategory_needs_a_parent_in_the_same_department()
    {
        var first = NewDepartment("First");
        var second = NewDepartment("Second");
        var foreign = Add(first, "Foreign").Value;

        var result = Add(second, "Orphan", foreign.Id);

        Assert.Equal("ParentCatagoryNotFound", Assert.Single(result.Errors).Code);
        Assert.Empty(second.Catagories);
    }

    [Fact]
    public void A_subcategory_cannot_have_subcategories()
    {
        var department = NewDepartment();
        var parent = Add(department, "Customers").Value;
        var child = Add(department, "Installations", parent.Id).Value;

        var result = Add(department, "Too deep", child.Id);

        Assert.Equal("SubcategoryDepthExceeded", Assert.Single(result.Errors).Code);
        Assert.Equal(2, department.Catagories.Count);
    }

    [Fact]
    public void A_closed_category_takes_no_new_subcategories()
    {
        var department = NewDepartment();
        var parent = Add(department, "Customers").Value;
        Assert.True(department.CloseCatagory(parent.Id, DateTime.UtcNow.AddMinutes(1)).IsSuccess);

        Assert.Equal("CatagoryClosed", Assert.Single(Add(department, "Late", parent.Id).Errors).Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(99)]
    public void Only_the_known_visibilities_are_accepted(int value)
    {
        var department = NewDepartment();

        var result = Add(department, "Customers", visibility: (CatagoryVisibility)value);

        Assert.Equal("InvalidCatagoryVisibility", Assert.Single(result.Errors).Code);
        Assert.Empty(department.Catagories);
    }

    [Fact]
    public void Visibility_changes_for_an_existing_category_only()
    {
        var department = NewDepartment();
        var category = Add(department, "Customers").Value;

        Assert.True(department.SetCatagoryVisibility(category.Id, CatagoryVisibility.Everyone).IsSuccess);
        Assert.Equal(CatagoryVisibility.Everyone, category.Visibility);

        Assert.Equal("InvalidCatagoryVisibility",
            Assert.Single(department.SetCatagoryVisibility(category.Id, (CatagoryVisibility)0).Errors).Code);
        Assert.Equal(CatagoryVisibility.Everyone, category.Visibility);

        var unknown = department.SetCatagoryVisibility(CatagoryId.Create(Guid.NewGuid()).Value, CatagoryVisibility.Everyone);
        Assert.Equal("CatagoryNotFound", Assert.Single(unknown.Errors).Code);
    }

    [Fact]
    public void A_category_moves_to_another_department_together_with_its_subcategories_and_work()
    {
        var source = NewDepartment("Source");
        var target = NewDepartment("Target");
        var parent = Add(source, "Customers").Value;
        var child = Add(source, "Installations", parent.Id).Value;
        var stays = Add(source, "Internal").Value;
        var task = source.AddTask(parent.Id, TaskName.Create("Work").Value, DateTime.UtcNow).Value;

        Assert.True(source.TransferCatagoryTo(target, parent.Id).IsSuccess);

        Assert.Equal(new[] { stays.Id }, source.Catagories.Select(item => item.Id));
        Assert.Equal(new[] { parent.Id, child.Id }, target.Catagories.Select(item => item.Id));
        Assert.All(new[] { parent, child }, item => Assert.Equal(target.Id, item.DepartmentId));
        Assert.Equal(source.Id, stays.DepartmentId);
        Assert.Equal(parent.Id, task.CatagoryId);
        Assert.Contains(task, parent.Tasks);
    }

    [Fact]
    public void A_subcategory_cannot_be_moved_on_its_own()
    {
        var source = NewDepartment("Source");
        var target = NewDepartment("Target");
        var parent = Add(source, "Customers").Value;
        var child = Add(source, "Installations", parent.Id).Value;

        var result = source.TransferCatagoryTo(target, child.Id);

        Assert.Equal("SubcategoryChargeFixed", Assert.Single(result.Errors).Code);
        Assert.Equal(2, source.Catagories.Count);
        Assert.Empty(target.Catagories);
    }

    [Fact]
    public void A_category_cannot_be_moved_to_its_own_department_or_to_none()
    {
        var department = NewDepartment();
        var category = Add(department, "Customers").Value;

        Assert.Equal("TargetDepartmentRequired", Assert.Single(department.TransferCatagoryTo(department, category.Id).Errors).Code);
        Assert.Equal("TargetDepartmentRequired", Assert.Single(department.TransferCatagoryTo(null!, category.Id).Errors).Code);
        Assert.Single(department.Catagories);
    }

    [Fact]
    public void The_charged_department_can_change_while_no_time_is_registered()
    {
        var source = NewDepartment("Source");
        var target = NewDepartment("Target");
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var category = Add(source, "Customers").Value;

        var result = _planning.ChangeChargedDepartment(manager, source, target, [source.Id, target.Id], category.Id, timeIsRegistered: false);

        Assert.True(result.IsSuccess);
        Assert.Equal(target.Id, category.DepartmentId);
    }

    [Fact]
    public void The_charged_department_is_locked_once_time_is_registered_even_for_an_administrator()
    {
        var source = NewDepartment("Source");
        var target = NewDepartment("Target");
        var admin = NewEmployee(SystemPermission.Administrator);
        var category = Add(source, "Customers").Value;

        var result = _planning.ChangeChargedDepartment(admin, source, target, [], category.Id, timeIsRegistered: true);

        Assert.Equal("ChargedDepartmentLocked", Assert.Single(result.Errors).Code);
        Assert.Equal(source.Id, category.DepartmentId);
        Assert.Single(source.Catagories);
        Assert.Empty(target.Catagories);
    }

    [Fact]
    public void A_manager_must_be_able_to_plan_in_both_departments_to_change_the_charge()
    {
        var source = NewDepartment("Source");
        var target = NewDepartment("Target");
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var category = Add(source, "Customers").Value;

        var intoUnmanaged = _planning.ChangeChargedDepartment(manager, source, target, [source.Id], category.Id, false);
        var outOfUnmanaged = _planning.ChangeChargedDepartment(manager, source, target, [target.Id], category.Id, false);

        Assert.Equal("WorkPlanningForbidden", Assert.Single(intoUnmanaged.Errors).Code);
        Assert.Equal("WorkPlanningForbidden", Assert.Single(outOfUnmanaged.Errors).Code);
        Assert.Equal(source.Id, category.DepartmentId);
    }

    [Fact]
    public void Visibility_follows_the_planning_permission()
    {
        var department = NewDepartment();
        var other = NewDepartment("Other");
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var category = Add(department, "Customers").Value;

        var allowed = _planning.UpdateCatagoryVisibility(manager, department, [department.Id], category.Id, CatagoryVisibility.Everyone);
        var forbidden = _planning.UpdateCatagoryVisibility(manager, department, [other.Id], category.Id, CatagoryVisibility.SelectedDepartments);

        Assert.True(allowed.IsSuccess);
        Assert.Equal("WorkPlanningForbidden", Assert.Single(forbidden.Errors).Code);
        Assert.Equal(CatagoryVisibility.Everyone, category.Visibility);
    }

    [Fact]
    public void A_manager_creates_a_subcategory_with_visibility_through_the_planning_service()
    {
        var department = NewDepartment();
        var manager = NewEmployee(SystemPermission.DepartmentManager);
        var parent = _planning.CreateCatagory(manager, department, [department.Id], CatagoryName.Create("Customers").Value,
            false, null, DateTime.UtcNow).Value;

        var child = _planning.CreateCatagory(manager, department, [department.Id], CatagoryName.Create("Installations").Value,
            false, null, DateTime.UtcNow, parent.Id, CatagoryVisibility.Everyone);

        Assert.True(child.IsSuccess);
        Assert.Equal((parent.Id, CatagoryVisibility.Everyone), (child.Value.ParentId, child.Value.Visibility));
    }
}
