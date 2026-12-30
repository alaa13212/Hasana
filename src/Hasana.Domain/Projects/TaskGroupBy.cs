namespace Hasana.Domain.Projects;

/// <summary>What the tasks inside each section of a project's List or Board are grouped by.</summary>
public enum TaskGroupBy
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The person assigned.</summary>
    Assignee,

    /// <summary>The status.</summary>
    Status,

    /// <summary>The Due date.</summary>
    DueDate,

    /// <summary>The day the task was completed.</summary>
    CompletedOn,

    /// <summary>One of the project's Dropdown, Date or Duration fields.</summary>
    Field,
}
