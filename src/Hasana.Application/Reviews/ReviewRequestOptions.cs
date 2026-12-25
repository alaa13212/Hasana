using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, those among them the owning project requires, the teams they may route through, the Review types the task offers, and the deliverable kinds it offers.</summary>
public sealed record ReviewRequestOptions(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required, IReadOnlyList<TeamSummary>? Teams = null, IReadOnlyList<OfferedReviewType>? Types = null, IReadOnlyList<DeliverableKindView>? Kinds = null)
{
    /// <summary>Nothing to offer, as when the caller may not ask for a review of the task.</summary>
    public static ReviewRequestOptions None { get; } = new([], []);

    /// <summary>The teams the caller may route a request through; empty for none.</summary>
    public IReadOnlyList<TeamSummary> Teams { get; init; } = Teams ?? [];

    /// <summary>The Review types the task offers; empty for none.</summary>
    public IReadOnlyList<OfferedReviewType> Types { get; init; } = Types ?? [];

    /// <summary>The deliverable kinds the task offers; empty for none.</summary>
    public IReadOnlyList<DeliverableKindView> Kinds { get; init; } = Kinds ?? [];

    /// <summary>What <paramref name="readout" /> offers.</summary>
    public static ReviewRequestOptions From(ReviewRequestReadout readout) => new(readout.Candidates, readout.Required, readout.Teams, readout.Types, readout.Kinds);
}

/// <summary>The people, teams, Review types and deliverable kinds a request for a review of a task may name.</summary>
public readonly record struct ReviewRequestReadout(
    IReadOnlyList<PersonSummary> Candidates,
    IReadOnlyList<PersonSummary> Required,
    IReadOnlyList<TeamSummary> Teams,
    IReadOnlyList<OfferedReviewType> Types,
    IReadOnlyList<DeliverableKindView> Kinds);
