using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, those among them the owning project requires, the teams they may route through, the Review types the task offers, and the deliverable kinds it offers.</summary>
public sealed record ReviewRequestOptions(
    IReadOnlyList<PersonSummary> Candidates,
    IReadOnlyList<PersonSummary> Required,
    IReadOnlyList<TeamSummary> Teams,
    IReadOnlyList<OfferedReviewType> Types,
    IReadOnlyList<DeliverableKindView> Kinds)
{
    /// <summary>Nothing to offer, as when the caller may not ask for a review of the task.</summary>
    public static ReviewRequestOptions None { get; } = new([], [], [], [], []);
}
