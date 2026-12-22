namespace Hasana.Domain.Tasks;

/// <summary>Why two tasks cannot be linked by a new dependency.</summary>
public enum DependencyFault
{
    None,

    /// <summary>A task would wait on itself, directly or through others.</summary>
    Circle,

    /// <summary>One of the two has <see cref="Dependency.MAX_PER_TASK" /> links already.</summary>
    PastLimit,
}
