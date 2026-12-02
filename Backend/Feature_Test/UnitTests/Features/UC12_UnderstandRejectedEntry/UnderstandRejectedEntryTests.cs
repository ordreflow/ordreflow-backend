using Domain.ValueObjects;
using static Feature_Test.UnitTests.Features.DomainTestData;

namespace Feature_Test.UnitTests.Features.UC12_UnderstandRejectedEntry;

// UC-12: Understand a rejected entry (#59)
public sealed class UnderstandRejectedEntryTests
{
    [Fact]
    public void Rejected_entry_shows_the_reviewers_reason()
    {
        var entry = RejectedEntry(NewEmployeeId(), "  Wrong task  ");

        Assert.Equal(TimeEntryStatus.Rejected, entry.CurrentStatus);
        Assert.Equal("Wrong task", entry.CurrentRejectionReason!.Value);
    }

    [Fact]
    public void Entries_that_are_not_rejected_have_no_reason()
    {
        Assert.Null(ReadyEntry(NewEmployeeId()).CurrentRejectionReason);
        Assert.Null(ApprovedEntry(NewEmployeeId()).CurrentRejectionReason);
    }

    [Fact]
    public void Latest_rejection_reason_is_shown_after_repeated_rejections()
    {
        var owner = NewEmployeeId();
        var entry = RejectedEntry(owner, "First reason");
        Assert.True(entry.Resubmit(owner, CurrentWeek, Now.AddMinutes(2)).IsSuccess);

        Assert.True(entry.Reject(NewEmployeeId(), "Second reason", Now.AddMinutes(3), allowSelfReview: false).IsSuccess);

        Assert.Equal("Second reason", entry.CurrentRejectionReason!.Value);
        Assert.Equal(2, entry.Reviews.Count);
    }

    [Fact]
    public void Resubmitting_clears_the_current_reason_but_keeps_the_review_history()
    {
        var owner = NewEmployeeId();
        var entry = RejectedEntry(owner, "Wrong task");

        Assert.True(entry.Resubmit(owner, CurrentWeek, Now.AddMinutes(2)).IsSuccess);

        Assert.Equal(TimeEntryStatus.ReadyForApproval, entry.CurrentStatus);
        Assert.Null(entry.CurrentRejectionReason);
        Assert.Equal("Wrong task", Assert.Single(entry.Reviews).Description!.Value);
    }

    [Fact]
    public void Only_a_rejected_entry_can_be_resubmitted()
    {
        var owner = NewEmployeeId();

        Assert.Equal("TimeEntryNotRejected", Code(ReadyEntry(owner).Resubmit(owner, CurrentWeek, Now.AddMinutes(2))));
        Assert.Equal("TimeEntryNotRejected", Code(ApprovedEntry(owner).Resubmit(owner, CurrentWeek, Now.AddMinutes(2))));
    }

    [Fact]
    public void Only_the_owner_can_resubmit_and_only_inside_the_permitted_period()
    {
        var owner = NewEmployeeId();
        var entry = RejectedEntry(owner);

        Assert.Equal("EntryOwnerMismatch", Code(entry.Resubmit(NewEmployeeId(), CurrentWeek, Now.AddMinutes(2))));
        Assert.Equal("WorkDateNotPermitted", Code(entry.Resubmit(owner, Period(Today.AddDays(7), Today.AddDays(13)), Now.AddMinutes(2))));
        Assert.Equal(TimeEntryStatus.Rejected, entry.CurrentStatus);
    }
}
