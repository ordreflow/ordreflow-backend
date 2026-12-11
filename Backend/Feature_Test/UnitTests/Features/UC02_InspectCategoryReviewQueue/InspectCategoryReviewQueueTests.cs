using Domain.Entities;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC02_InspectCategoryReviewQueue;

// UC-02: Inspect the category review queue (#49)
public sealed class InspectCategoryReviewQueueTests
{
    [Fact]
    public void Employee_with_category_reviewer_permission_may_review()
    {
        Assert.True(NewEmployee(SystemPermission.CatagoryReviewer).CanReviewTimeEntries());
    }

    [Theory]
    [InlineData(SystemPermission.DepartmentManager)]
    [InlineData(SystemPermission.Payroll)]
    [InlineData(SystemPermission.Administrator)]
    public void Other_permissions_do_not_give_access_to_the_review_queue(SystemPermission permission)
    {
        Assert.False(NewEmployee(permission).CanReviewTimeEntries());
    }

    [Fact]
    public void Deactivated_reviewer_loses_access_to_the_queue()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);

        reviewer.Deactivate();

        Assert.False(reviewer.CanReviewTimeEntries());
    }

    [Fact]
    public void Revoking_the_reviewer_permission_removes_queue_access()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);

        Assert.True(reviewer.RevokePermission(SystemPermission.CatagoryReviewer).IsSuccess);

        Assert.False(reviewer.CanReviewTimeEntries());
    }

    [Fact]
    public void Reviewer_is_linked_to_a_specific_category()
    {
        var reviewerId = NewEmployeeId();
        var categoryId = CatagoryId.Create(Guid.NewGuid()).Value;

        var link = CatagoryReviewer.Create(reviewerId, categoryId);

        Assert.True(link.IsSuccess);
        Assert.Equal(reviewerId, link.Value.EmployeeId);
        Assert.Equal(categoryId, link.Value.CatagoryId);
        Assert.Equal("ReviewerRequired", Code(CatagoryReviewer.Create(null!, categoryId)));
        Assert.Equal("ReviewerRequired", Code(CatagoryReviewer.Create(reviewerId, null!)));
    }

    [Fact]
    public void Newly_registered_entries_wait_in_the_queue_and_leave_it_once_decided()
    {
        var entry = ReadyEntry(NewEmployeeId());
        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);

        Assert.True(entry.Approve(NewEmployeeId(), Now.AddMinutes(1), allowSelfReview: false).IsSuccess);

        Assert.Equal(TimeEntryStatus.Approved, entry.CurrentStatus);
    }
}
