using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, those among them the owning project requires, the teams they may route through, the Review types the task offers, and the deliverable kinds it offers.</summary>
public sealed record ReviewRequestOptions(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required, IReadOnlyList<TeamSummary>? Teams = null, IReadOnlyList<OfferedReviewType>? Types = null, IReadOnlyList<DeliverableKindView>? Kinds = null)
{
    /// <summary>The deliverable kinds the task offers; empty for none.</summary>
    public IReadOnlyList<DeliverableKindView> Kinds { get; init; } = Kinds ?? [];
}
