using Hasana.Domain.People;

namespace Hasana.Domain.Activity;

/// <summary>An entry that can hold a description change, whether of a task, a project, a goal or a template.</summary>
public interface IDescriptionEntry : IActivityEntry
{
    /// <summary>The id of the person behind the change; null when it was made by no person.</summary>
    long? ActorId { get; }

    ActorKind ActorKind { get; }

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    IDescriptionRevision? DescriptionRevision { get; }
}
