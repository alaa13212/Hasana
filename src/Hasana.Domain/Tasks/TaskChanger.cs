namespace Hasana.Domain.Tasks;

/// <summary>An Actor about to change a task, and whether it may change it.</summary>
/// <param name="PersonId">The id of the person changing it; null for an Actor that is no person.</param>
public readonly record struct TaskChanger(long? PersonId, bool CanChangeTask)
{
    /// <summary>Whether the Actor is a Rule.</summary>
    public bool IsRule { get; init; }

    /// <summary>Whether the Actor is the person with <paramref name="personId" />; an Actor that is no person is nobody's stand-in, even where the id is null.</summary>
    public bool Is(long? personId) => PersonId is not null && PersonId == personId;
}
