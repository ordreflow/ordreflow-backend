using Domain.Aggregate;
using Domain.Entities;
using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC16_RouteReviewByCategory;

// UC-16: Route review by category (#63)
// An entry is routed to the reviewers linked to the category of its current task.
public sealed class RouteReviewByCategoryTests
{
    private readonly TimeEntryReviewDomainService _service = new();
    private static readonly TimeEntryReviewPolicy Policy = new(AllowSelfReview: false);

    private sealed record Scenario(Department Department, Catagory Design, Catagory Support, TimeEntry Entry);

    private static Scenario EntryInDesign()
    {
        var department = NewDepartment();
        var design = AddCategory(department, name: "Design");
        var support = AddCategory(department, name: "Support");
        var task = AddTask(department, design.Id);
        return new Scenario(department, design, support, ReadyEntry(NewEmployeeId(), task.Id));
    }

    // Mirrors what Application resolves before calling the domain service.
    private static bool IsAssigned(IEnumerable<CatagoryReviewer> links, Employee reviewer, Department department, TimeEntry entry)
    {
        var category = department.FindCatagoryForTask(entry.CurrentTaskId!);
        return category is not null && links.Any(link => link.EmployeeId == reviewer.Id && link.CatagoryId == category.Id);
    }

    [Fact]
    public void Reviewer_linked_to_the_entrys_category_can_decide()
    {
        var scenario = EntryInDesign();
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);
        var links = new[] { CatagoryReviewer.Create(reviewer.Id, scenario.Design.Id).Value };

        var result = _service.Approve(scenario.Entry, reviewer,
            IsAssigned(links, reviewer, scenario.Department, scenario.Entry), Policy, Now.AddMinutes(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(TimeEntryStatus.Approved, scenario.Entry.CurrentStatus);
    }

    [Fact]
    public void Reviewer_of_another_category_cannot_decide()
    {
        var scenario = EntryInDesign();
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);
        var links = new[] { CatagoryReviewer.Create(reviewer.Id, scenario.Support.Id).Value };

        var result = _service.Reject(scenario.Entry, reviewer,
            IsAssigned(links, reviewer, scenario.Department, scenario.Entry), Policy, Now.AddMinutes(1), "No");

        Assert.Equal("ReviewScopeForbidden", Code(result));
        Assert.Equal(TimeEntryStatus.ReadyForApproval, scenario.Entry.CurrentStatus);
        Assert.Empty(scenario.Entry.Reviews);
    }

    [Fact]
    public void Category_link_without_the_reviewer_permission_is_not_enough()
    {
        var scenario = EntryInDesign();
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);
        var links = new[] { CatagoryReviewer.Create(reviewer.Id, scenario.Design.Id).Value };
        reviewer.RevokePermission(SystemPermission.CatagoryReviewer);

        var result = _service.Approve(scenario.Entry, reviewer,
            IsAssigned(links, reviewer, scenario.Department, scenario.Entry), Policy, Now.AddMinutes(1));

        Assert.Equal("ReviewForbidden", Code(result));
    }

    [Fact]
    public void Several_reviewers_can_share_a_category()
    {
        var scenario = EntryInDesign();
        var first = NewEmployee(SystemPermission.CatagoryReviewer);
        var second = NewEmployee(SystemPermission.CatagoryReviewer);
        var links = new[]
        {
            CatagoryReviewer.Create(first.Id, scenario.Design.Id).Value,
            CatagoryReviewer.Create(second.Id, scenario.Design.Id).Value
        };

        Assert.True(IsAssigned(links, first, scenario.Department, scenario.Entry));
        Assert.True(IsAssigned(links, second, scenario.Department, scenario.Entry));
        Assert.True(_service.Approve(scenario.Entry, second, true, Policy, Now.AddMinutes(1)).IsSuccess);
        Assert.Equal("TimeEntryNotReady", Code(_service.Approve(scenario.Entry, first, true, Policy, Now.AddMinutes(2))));
    }
}
