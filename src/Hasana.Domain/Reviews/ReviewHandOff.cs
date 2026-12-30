namespace Hasana.Domain.Reviews;

/// <summary>A reviewer's handing of a deliverable review to a teammate, and when.</summary>
public readonly record struct ReviewHandOff(long FromPersonId, long ToPersonId, DateTimeOffset At)
{
    /// <summary>The ids of the project's Required reviewers as the review is handed on.</summary>
    public IReadOnlyCollection<long> RequiredIds { get; init; } = [];
}
