using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>A Recorded decision as a list shows it.</summary>
/// <param name="Deciders">The people who decided, by name.</param>
/// <param name="WithdrawnBy">Who withdrew it; null while it stands.</param>
public sealed record RecordedDecisionSummary(
    long Id,
    long ProjectId,
    string What,
    DateOnly DecidedOn,
    IReadOnlyList<PersonSummary> Deciders,
    PersonSummary? WithdrawnBy = null,
    DateTimeOffset? WithdrawnAt = null)
{
    /// <summary>Whether it was withdrawn.</summary>
    public bool IsWithdrawn => WithdrawnAt is not null;

    /// <summary>The summary of <paramref name="decision" />, read with its deciders and who withdrew it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision) =>
        new(decision.Id, decision.ProjectId, decision.What, decision.DecidedOn, PersonSummary.ByName(decision.Deciders.Select(decider => decider.Person)),
            decision.WithdrawnBy is { } by ? PersonSummary.From(by) : null, decision.WithdrawnAt);
}
