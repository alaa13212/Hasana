using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A reviewer of a deliverable, with the Approve or objection that counts now, if any.</summary>
/// <param name="IsApprovedBeforeChange">Whether they approved the current round before its attachments last changed, and have not answered since.</param>
public sealed record ReviewerView(PersonSummary Person, Verdict? Standing = null, bool IsFromEarlierRound = false, bool IsRequired = false, bool IsApprovedBeforeChange = false)
{
    /// <summary>Whether their agent gave, for them, the last Approve or objection they have.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>Whether their account is deactivated.</summary>
    public bool IsDeactivated { get; init; }

    /// <summary>Whether they were deactivated before they answered.</summary>
    public bool IsGone => IsDeactivated && Standing is null;

    /// <summary>The Required reviewer whose review they took over and whose Approve theirs counts for; null for none.</summary>
    public PersonSummary? StandsInFor { get; init; }

    /// <summary>The view of <paramref name="reviewer" /> on <paramref name="deliverable" />, which needs the reviewer's person and whom they stand in for loaded.</summary>
    public static ReviewerView From(Deliverable deliverable, ReviewReviewer reviewer) =>
        new(PersonSummary.From(reviewer.Person), deliverable.StandingOf(reviewer.PersonId),
            deliverable.IsFromEarlierRound(reviewer.PersonId), reviewer.IsRequired, deliverable.IsApprovedBeforeChange(reviewer.PersonId))
        {
            IsByAgent = deliverable.IsLastAnswerByAgent(reviewer.PersonId),
            IsDeactivated = reviewer.IsDeactivated,
            StandsInFor = reviewer is { IsRequired: true, StandsInFor: { } required } ? PersonSummary.From(required) : null,
        };

    /// <summary>The view of <paramref name="person" />, who has not answered.</summary>
    public static ReviewerView Asked(PersonSummary person) => new(person);

    /// <summary>The reviewer with <paramref name="verdict" /> as what counts now; null for nothing yet.</summary>
    public ReviewerView Answering(Verdict? verdict) => new(Person, verdict, IsRequired: IsRequired) { IsDeactivated = IsDeactivated, StandsInFor = StandsInFor };
}
