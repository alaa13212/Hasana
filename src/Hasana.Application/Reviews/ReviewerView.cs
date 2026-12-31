using System.Text.Json.Serialization;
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

    /// <summary>Whether it is their own work, as that of the assignee of the task whose Expected deliverable it stands for.</summary>
    public bool IsOwnWork { get; init; }

    /// <summary>Whether they stay a reviewer of it though it is their own work.</summary>
    public bool IsKept { get; init; }

    /// <summary>Whether they were deactivated before they answered.</summary>
    public bool IsGone => IsDeactivated && Standing is null;

    /// <summary>Whether their Approve or objection is missing and they can give it.</summary>
    [JsonIgnore]
    public bool IsWaitedFor => Standing is null && !IsDeactivated && !IsOwnWork;

    /// <summary>Those the project requires whose review they took over and whose Approve theirs counts for; empty for none.</summary>
    public IReadOnlyList<PersonSummary> StandsInFor { get; init; } = [];

    /// <summary>The view of <paramref name="reviewer" /> on what <paramref name="reviewed" /> holds, which needs the reviewer's person loaded.</summary>
    public static ReviewerView From(ReviewReviewer reviewer, ReviewedDeliverable reviewed) =>
        new(PersonSummary.From(reviewer.Person), reviewed.Deliverable.StandingOf(reviewer.PersonId),
            reviewed.Deliverable.IsFromEarlierRound(reviewer.PersonId), reviewer.IsRequired, reviewed.Deliverable.IsApprovedBeforeChange(reviewer.PersonId))
        {
            IsByAgent = reviewed.Deliverable.IsLastAnswerByAgent(reviewer.PersonId),
            IsDeactivated = reviewer.IsDeactivated,
            IsOwnWork = reviewed.Deliverable.IsOwnWorkOf(reviewer.PersonId),
            IsKept = reviewed.Deliverable.KeepsReviewer(reviewer.PersonId),
            StandsInFor = reviewer.IsRequired ? reviewed.Required.Where(person => reviewer.StandsInForIds.Contains(person.Id)).ToList() : [],
        };

    /// <summary>The view of <paramref name="person" />, who has not answered.</summary>
    public static ReviewerView Asked(PersonSummary person) => new(person);

    /// <summary>The reviewer with <paramref name="verdict" /> as what counts now; null for nothing yet.</summary>
    public ReviewerView Answering(Verdict? verdict) => new(Person, verdict, IsRequired: IsRequired) { IsDeactivated = IsDeactivated, IsOwnWork = IsOwnWork, IsKept = IsKept, StandsInFor = StandsInFor };
}

/// <summary>A deliverable under review, and the Required reviewers of the project that owns its task.</summary>
public readonly record struct ReviewedDeliverable(Deliverable Deliverable, IReadOnlyList<PersonSummary> Required);
