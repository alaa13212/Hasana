namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict, a decision or the answers to a Wizard round waited for on a task, with everyone they are asked of.</summary>
internal sealed class WaitingAnswer
{
    public required long TaskId { get; init; }

    public required long AuthorId { get; init; }

    /// <summary>The team that waits to route it; null for none.</summary>
    public required long? TeamId { get; init; }

    public required DateTimeOffset AskedAt { get; init; }

    /// <summary>The reviewers whose verdict is waited for.</summary>
    public IReadOnlyList<long> ReviewerIds { get; init; } = [];

    /// <summary>The person whose decision or answers are waited for; null for none.</summary>
    public long? AnswererId { get; init; }

    /// <summary>Whether the person with <paramref name="personId" /> owes it, with <paramref name="routers" /> being the people asked to act for each team.</summary>
    public bool IsOwedBy(long personId, IReadOnlyDictionary<long, long[]> routers) =>
        AnswererId == personId || ReviewerIds.Contains(personId) || (TeamId is { } teamId && AuthorId != personId && routers[teamId].Contains(personId));
}
