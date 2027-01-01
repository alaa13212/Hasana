namespace Hasana.Domain.Projects;

/// <summary>How a list of tasks is ordered.</summary>
public enum TaskSort
{
    /// <summary>In the section's own order.</summary>
    Position,

    /// <summary>By name.</summary>
    Name,

    /// <summary>By the name of the person assigned, tasks assigned to nobody last.</summary>
    Assignee,

    /// <summary>In the order a task goes through its statuses.</summary>
    Status,

    /// <summary>Earliest Due date first, tasks without one last.</summary>
    DueDate,

    /// <summary>Earliest Original due date first, tasks without one last.</summary>
    OriginalDueDate,

    /// <summary>The first created first.</summary>
    CreatedAt,

    /// <summary>Most Due date pushes people made first.</summary>
    PushCount,

    /// <summary>By the value of a Custom field, tasks without one last.</summary>
    Field,
}
