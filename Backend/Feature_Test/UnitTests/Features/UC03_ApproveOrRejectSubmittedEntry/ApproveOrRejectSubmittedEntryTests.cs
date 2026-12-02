using Domain.Services;
using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC03_ApproveOrRejectSubmittedEntry;

// UC-03: Approve or reject a submitted entry (#50)
public sealed class ApproveOrRejectSubmittedEntryTests
{
    private readonly TimeEntryReviewDomainService _service = new();
    private static readonly TimeEntryReviewPolicy NoSelfReview = new(AllowSelfReview: false);
    private static readonly DateTime ReviewedAt = Now.AddMinutes(5);

    [Fact]
    public void Assigned_reviewer_approves_a_ready_entry()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);
        var entry = ReadyEntry(NewEmployeeId());

        var result = _service.Approve(entry, reviewer, assignedToCurrentCategory: true, NoSelfReview, ReviewedAt);

        Assert.True(result.IsSuccess);
        Assert.Equal(TimeEntryStatus.Approved, entry.CurrentStatus);
        Assert.Equal(reviewer.Id, entry.CurrentAudit!.ActorId);
        var review = Assert.Single(entry.Reviews);
        Assert.Equal(ReviewStatus.Approved, review.Status);
        Assert.Null(review.Description);
        Assert.Equal(2, entry.Audits.Count);
    }

    [Fact]
    public void Assigned_reviewer_rejects_a_ready_entry_with_a_trimmed_reason()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);
        var entry = ReadyEntry(NewEmployeeId());

        var result = _service.Reject(entry, reviewer, true, NoSelfReview, ReviewedAt, "  Wrong task  ");

        Assert.True(result.IsSuccess);
        Assert.Equal(TimeEntryStatus.Rejected, entry.CurrentStatus);
        Assert.Equal("Wrong task", Assert.Single(entry.Reviews).Description!.Value);
    }

    [Theory]
    [InlineData(null, "RejectReasonRequired")]
    [InlineData("   ", "RejectReasonRequired")]
    public void Rejection_without_a_reason_changes_nothing(string? reason, string expectedCode)
    {
        var entry = ReadyEntry(NewEmployeeId());

        var result = _service.Reject(entry, NewEmployee(SystemPermission.CatagoryReviewer), true, NoSelfReview, ReviewedAt, reason);

        Assert.Equal(expectedCode, Code(result));
        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
        Assert.Empty(entry.Reviews);
        Assert.Equal(1, entry.Revision);
    }

    [Fact]
    public void Rejection_reason_cannot_exceed_1000_characters()
    {
        var entry = ReadyEntry(NewEmployeeId());

        var result = _service.Reject(entry, NewEmployee(SystemPermission.CatagoryReviewer), true, NoSelfReview, ReviewedAt,
            new string('x', 1001));

        Assert.Equal("RejectReasonTooLong", Code(result));
    }

    [Fact]
    public void Employee_without_reviewer_permission_cannot_decide()
    {
        var entry = ReadyEntry(NewEmployeeId());

        var result = _service.Approve(entry, NewEmployee(), true, NoSelfReview, ReviewedAt);

        Assert.Equal("ReviewForbidden", Code(result));
        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
    }

    [Fact]
    public void Self_review_follows_the_review_policy()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);

        var forbidden = _service.Approve(ReadyEntry(reviewer.Id), reviewer, true, NoSelfReview, ReviewedAt);
        var allowed = _service.Approve(ReadyEntry(reviewer.Id), reviewer, true, new TimeEntryReviewPolicy(true), ReviewedAt);

        Assert.Equal("SelfReviewForbidden", Code(forbidden));
        Assert.True(allowed.IsSuccess);
    }

    [Fact]
    public void Decided_entry_cannot_be_reviewed_again()
    {
        var entry = ApprovedEntry(NewEmployeeId());

        var result = _service.Reject(entry, NewEmployee(SystemPermission.CatagoryReviewer), true, NoSelfReview, ReviewedAt, "Late");

        Assert.Equal("TimeEntryNotReady", Code(result));
        Assert.Single(entry.Reviews);
    }

    [Fact]
    public void Review_requires_a_policy_and_a_utc_timestamp()
    {
        var reviewer = NewEmployee(SystemPermission.CatagoryReviewer);

        Assert.Equal("ReviewPolicyRequired", Code(_service.Approve(ReadyEntry(NewEmployeeId()), reviewer, true, null!, ReviewedAt)));
        Assert.Equal("ReviewTimeUtcRequired", Code(_service.Approve(ReadyEntry(NewEmployeeId()), reviewer, true, NoSelfReview,
            DateTime.SpecifyKind(ReviewedAt, DateTimeKind.Unspecified))));
    }
}
