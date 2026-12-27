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
}
