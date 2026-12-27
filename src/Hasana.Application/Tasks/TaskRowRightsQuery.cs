namespace Hasana.Application.Tasks;

/// <summary>What a list asks of its rows' rights: the tasks they show.</summary>
public sealed class TaskRowRightsQuery
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>What the pane of <paramref name="task" /> asks of its subtasks.</summary>
    public static TaskRowRightsQuery OfSubtasks(TaskDetail task) => new() { TaskIds = task.Subtasks.Select(subtask => subtask.Id).ToList() };
}
