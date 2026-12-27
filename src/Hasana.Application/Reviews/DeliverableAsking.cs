using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>What stands beside a <see cref="DeliverableForm" /> that is shown while it is sent: who asks and when, the id it shows under, and what the ids of the form name.</summary>
public sealed record DeliverableAsking(long Id, PersonSummary Author, DateTimeOffset At)
{
    public IReadOnlyList<PersonSummary> Reviewers { get; init; } = [];

    /// <summary>The team asked to route it; null when people are named.</summary>
    public TeamSummary? Team { get; init; }

    /// <summary>The name it takes: the form's, or that of its Review type.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The kind it is asked as; null for a plain deliverable.</summary>
    public DeliverableKindSummary? Kind { get; init; }
}
