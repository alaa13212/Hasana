using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>What a change to a Recorded decision does to what it supersedes: the links it adds, read with what they supersede, and the links it takes off.</summary>
internal sealed record SupersedingPlan(IReadOnlyList<SupersededDecision> Added, IReadOnlyList<SupersededDecision> Removed)
{
    /// <summary>A plan that changes nothing.</summary>
    public static SupersedingPlan None { get; } = new([], []);

    /// <summary>Whether it adds and takes off nothing.</summary>
    public bool IsEmpty => Added.Count == 0 && Removed.Count == 0;
}
