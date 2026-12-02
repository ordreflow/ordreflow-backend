using Domain.Services;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC09_FindSelectableAndAssignedWork;

// UC-09: Find selectable and assigned work (#56)
public sealed class FindSelectableAndAssignedWorkTests
{
    [Theory]
    // internalOnly, assignmentOnly, inAudience, hasAssignments, isAssigned, expected
    [InlineData(false, false, true, false, false, true)]   // general work in the employee's own audience
    [InlineData(false, false, false, false, false, false)] // general work outside the audience
    [InlineData(false, false, false, true, true, true)]    // assigned to the employee from outside the audience
    [InlineData(true, false, false, true, true, false)]    // internal-only category requires the audience
    [InlineData(true, false, true, false, false, true)]    // internal-only work inside the audience
    [InlineData(false, true, true, false, false, false)]   // assignment-only work before anyone is assigned
    [InlineData(false, true, true, true, true, true)]      // assignment-only work for its assignee
    [InlineData(false, false, true, true, false, false)]   // work assigned to someone else
    public void Work_is_selectable_according_to_audience_and_assignment(bool internalOnly, bool assignmentOnly,
        bool inAudience, bool hasAssignments, bool isAssigned, bool expected)
    {
        var department = NewDepartment();
        var category = AddCategory(department, internalOnly);
        var task = AddTask(department, category.Id, assignmentOnly);

        Assert.Equal(expected, WorkSelectionRules.IsSelectable(category, task, inAudience, hasAssignments, isAssigned));
    }

    [Fact]
    public void Closed_work_is_not_selectable()
    {
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);

        Assert.True(department.CloseTask(category.Id, task.Id, Now.AddMinutes(1)).IsSuccess);

        Assert.False(WorkSelectionRules.IsSelectable(category, task, true, false, false));
    }

    [Fact]
    public void Closing_a_category_hides_its_work_and_reopening_restores_it()
    {
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);

        Assert.True(department.CloseCatagory(category.Id, Now.AddMinutes(1)).IsSuccess);
        Assert.False(WorkSelectionRules.IsSelectable(category, task, true, false, false));

        Assert.True(department.ReopenCatagory(category.Id).IsSuccess);
        Assert.True(WorkSelectionRules.IsSelectable(category, task, true, false, false));
    }

    [Fact]
    public void Missing_category_or_task_is_never_selectable()
    {
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);

        Assert.False(WorkSelectionRules.IsSelectable(null!, task, true, false, false));
        Assert.False(WorkSelectionRules.IsSelectable(category, null!, true, false, false));
    }

    [Fact]
    public void Selectable_work_can_be_found_inside_its_department()
    {
        var department = NewDepartment();
        var category = AddCategory(department);
        var task = AddTask(department, category.Id);

        Assert.Same(category, department.FindCatagoryForTask(task.Id));
        Assert.Null(department.FindCatagoryForTask(NewTaskId()));
    }
}
