namespace Hasana.Domain.Activity;

/// <summary>An activity entry that can hold a description change, whether of a task, a project or a goal.</summary>
public interface IDescriptionEntry
{
    long ActorId { get; }

    /// <summary>Whether the actor's agent made the change for them.</summary>
    bool IsByAgent { get; }

    DateTimeOffset At { get; }

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    IDescriptionRevision? DescriptionRevision { get; }
}
