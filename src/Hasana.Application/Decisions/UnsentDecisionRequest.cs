using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Decisions;

/// <summary>What stands beside a <see cref="DecisionRequestForm" /> that is shown while it is sent: who asks and when, and whom the ids of the form name.</summary>
public sealed record UnsentDecisionRequest(PersonSummary Author, DateTimeOffset At)
{
    /// <summary>The person asked to decide; null when a team routes it.</summary>
    public PersonSummary? Decider { get; init; }

    /// <summary>The team asked to route it; null when a person is named.</summary>
    public TeamSummary? Team { get; init; }
}
