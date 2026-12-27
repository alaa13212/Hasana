using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What assigning the task named <paramref name="TaskName" /> asks.</summary>
public sealed record TaskAssignment(string TaskName, AssignTaskForm Form)
{
    /// <summary>What the task's row becomes once assigned; null when that is not known.</summary>
    public Func<TaskRow, TaskRow>? RowOnceMade { get; init; }

    /// <summary>The name of the person it goes to; null for none or when that is not known.</summary>
    public string? AssigneeName { get; init; }

    /// <summary>Says, while the change shows already, whether it is still to be sent; null to send it at once.</summary>
    public Func<Task<bool>>? ConfirmAsync { get; init; }
}
