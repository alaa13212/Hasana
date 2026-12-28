namespace Hasana.Server.Client.Components;

/// <summary>What a person has seen of the feed of the task with <paramref name="TaskId" />, the person with <paramref name="PersonId" />.</summary>
public sealed record FeedSight(long TaskId, long? PersonId)
{
    /// <summary>Whether Hasana could not be asked since the feed was read last.</summary>
    public bool IsUnknown { get; init; }

    /// <summary>When the latest entry was made that is noted as seen; null before any is.</summary>
    public DateTimeOffset? NotedUntil { get; init; }

    /// <summary>When the latest entry was made that they had seen as they opened the task, or that showed then when they never had; null until that is known.</summary>
    public DateTimeOffset? SeenUntil { get; init; }

    /// <summary>When the latest entry was made that showed as they came to the new ones; null before that.</summary>
    public DateTimeOffset? ReachedUntil { get; init; }

    /// <summary>When the earliest change was made that had been read as they came to the new ones, while earlier new ones had not; null when every new one had.</summary>
    public DateTimeOffset? ReachedFrom { get; init; }

    /// <summary>Whether they went on to the reviews without having come to everything new between the comments.</summary>
    public bool HasSkipped { get; init; }

    /// <summary>Whether they have come to <paramref name="entry" />.</summary>
    public bool HasReached(FeedEntry entry) => entry.At <= ReachedUntil && (entry.Change is null || ReachedFrom is null || entry.At >= ReachedFrom);
}
