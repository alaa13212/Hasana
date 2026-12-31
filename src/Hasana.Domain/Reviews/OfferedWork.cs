namespace Hasana.Domain.Reviews;

/// <summary>What a Deliverable has to hand over for an Expected deliverable: its link, empty for none, whether files are on its current round, and whether it is a pull request.</summary>
public readonly record struct OfferedWork(string Link, bool HasFiles, bool IsPullRequest)
{
    /// <summary>What <paramref name="deliverable" />, whose reviewers and rounds with their verdicts and attachments are loaded, has to hand over; null when it is sent back or its review is over.</summary>
    public static OfferedWork? Of(Deliverable deliverable) => IsOffered(deliverable.Outcome, deliverable.IsOver) ? HeldBy(deliverable) : null;

    /// <summary>What <paramref name="deliverable" />, whose rounds with their attachments are loaded, holds however its review stands.</summary>
    public static OfferedWork HeldBy(Deliverable deliverable) => new(deliverable.Link, deliverable.CurrentRound.Attachments.Count > 0, deliverable.PullRequest is not null);

    /// <summary>Whether it may fill an Expected deliverable of <paramref name="kind" />, which has to carry it; one of no kind, null, takes any once somebody is to approve it, as <paramref name="hasApprover" /> says.</summary>
    public bool Fills(CarriedKind? kind, bool hasApprover) => kind is { } carried ? carried.Takes(this) : hasApprover;

    /// <summary>Whether a Deliverable that came to <paramref name="outcome" />, on a round that is over or not, may fill an Expected deliverable.</summary>
    public static bool IsOffered(ReviewOutcome outcome, bool isOver) => VerdictRule.ExpectedStateOf(outcome, isOver) is ExpectedState.InReview or ExpectedState.Delivered;
}
