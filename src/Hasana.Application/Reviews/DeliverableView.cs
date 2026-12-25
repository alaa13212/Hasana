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
    string Link = "")
{
    /// <summary>Whether the reader keeps a draft of a Verdict on it.</summary>
    public bool HasDraft { get; init; }

    /// <summary>
    ///     The view of <paramref name="deliverable" /> as <paramref name="reading" /> reads it, which needs its team, kind, reviewers, and rounds
    ///     with their authors, verdicts and attachments loaded.
    /// </summary>
    public static DeliverableView From(Deliverable deliverable, ReviewReading reading)
    {
        List<ReviewReviewer> reviewers = deliverable.Reviewers
            .OrderBy(reviewer => reviewer.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(reviewer => reviewer.PersonId)
            .ToList();
        HashSet<long> waiting = deliverable.WaitingOn.ToHashSet();
        DeliverableRights rights = deliverable.RightsFor(reading.Viewer);
        ReviewRound current = deliverable.CurrentRound;
        return new DeliverableView(deliverable.Id, deliverable.Name, deliverable.IsOptional, deliverable.Rule, deliverable.Outcome, deliverable.IsOver,
            deliverable.Approvals, deliverable.ApprovalsNeeded,
            reviewers.Select(reviewer => ReviewerView.From(deliverable, reviewer)).ToList(),
            reviewers.Where(reviewer => waiting.Contains(reviewer.PersonId)).Select(reviewer => PersonSummary.From(reviewer.Person)).ToList(),
            deliverable.Rounds.Select(round => ReviewRoundView.From(round, new RoundReading(rights.CanAttach && round == current, reading.Texts))).ToList(),
            rights.CanAnswer,
            rights.CanResubmit, deliverable.ApprovalsAsked, rights.CanAttach,
            deliverable.Team is null ? null : TeamSummary.From(deliverable.Team),
            rights.CanDecline, rights.CanHand, rights.CanRoute, deliverable.IsPending, current.DueDate,
            !reading.Viewer.IsTaskClosed && deliverable.IsReviewLate(reading.Today), deliverable.TypeId, deliverable.Verdicts,
            deliverable.PullRequest is null ? null : PullRequestView.From(deliverable),
            deliverable.Kind is null ? null : DeliverableKindSummary.From(deliverable.Kind), deliverable.Link)
        {
            HasDraft = reading.HasDraft,
        };
    }
}
