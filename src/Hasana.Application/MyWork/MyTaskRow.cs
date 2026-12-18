using Hasana.Application.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>
///     A task as My Tasks lists it, with the project whose page shows it, null when no readable one does, whether the caller is its
///     assignee, whether it came back to them, and the review or decision they owe on it, if any.
/// </summary>
public sealed record MyTaskRow(TaskRow Task, long? ProjectId, bool IsAssigned, bool IsBack = false, OwedKind? Owed = null, DateOnly? AnswerDue = null)
{
    /// <summary>The row of <paramref name="task" /> for the person with <paramref name="personId" />, without what only their My Tasks knows.</summary>
    public static MyTaskRow From(TaskRow task, long personId) => new(task, null, task.Assignee?.Id == personId);
}
