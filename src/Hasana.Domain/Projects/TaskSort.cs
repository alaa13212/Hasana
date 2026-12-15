namespace Hasana.Domain.Projects;

/// <summary>How a project's List or Board orders its tasks.</summary>
public enum TaskSort
{
    /// <summary>In the section's own order.</summary>
    Position,

    /// <summary>Earliest Due date first, tasks without one last.</summary>
    DueDate,

    /// <summary>Earliest Original due date first, tasks without one last.</summary>
    OriginalDueDate,

    /// <summary>Most manual Due date pushes first.</summary>
    ManualPushCount,
}
