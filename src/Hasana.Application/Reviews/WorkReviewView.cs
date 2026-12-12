using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A task's Work review as its pane shows it: its current round, those it still waits on, every round, and what the caller may do.</summary>
public sealed record WorkReviewView(
    PersonSummary Author,
    ApprovalRule Rule,
    int Approvals,
    int ApprovalsNeeded,
    ReviewOutcome Outcome,
    bool IsOver,
    IReadOnlyList<PersonSummary> Reviewers,
    IReadOnlyList<PersonSummary> WaitingOn,
    IReadOnlyList<ReviewRoundView> Rounds,
    bool CanAnswer,
    bool CanResubmit,
    bool CanChange = false,
    bool CanCancel = false);
