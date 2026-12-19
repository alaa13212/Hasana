using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A deliverable as the pane shows it: how its current round stands, its reviewers, those it waits on, and every round.</summary>
public sealed record DeliverableView(
    long Id,
    string Name,
    bool IsOptional,
    ApprovalRule Rule,
    ReviewOutcome Outcome,
    bool IsOver,
    int Approvals,
    int ApprovalsNeeded,
    IReadOnlyList<ReviewerView> Reviewers,
    IReadOnlyList<PersonSummary> WaitingOn,
    IReadOnlyList<ReviewRoundView> Rounds,
    bool CanAnswer = false,
    bool CanResubmit = false,
    int? ApprovalsAsked = null,
    bool CanAttach = false,
    TeamSummary? Team = null,
    bool CanDecline = false,
    bool CanHand = false,
    bool CanRoute = false,
    bool IsPending = false,
    DateOnly? DueDate = null,
    bool IsLate = false,
    long? TypeId = null,
    VerdictNames? Verdicts = null,
    PullRequestView? PullRequest = null,
    DeliverableKindSummary? Kind = null,
    string Link = "");
