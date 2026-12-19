namespace Hasana.Application.Tasks;

/// <summary>Which side of a dependency the other task is on, seen from the task being changed.</summary>
public enum DependencyDirection
{
    /// <summary>The other task blocks this one: this task waits on it.</summary>
    BlockedBy,

    /// <summary>The other task is blocked by this one: it waits on this task.</summary>
    Blocking,
}
