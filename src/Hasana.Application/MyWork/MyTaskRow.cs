using Hasana.Application.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>
///     A task as My Tasks lists it, with the project whose page shows it, null when no readable one does, whether the caller is its
///     assignee, whether it came back to them, and the review or decision they owe on it, if any.
/// </summary>
public sealed record MyTaskRow(TaskRow Task, long? ProjectId, bool IsAssigned, bool IsBack = false, OwedKind? Owed = null, DateOnly? AnswerDue = null)
{
    /// <summary>The row of <paramref name="task" /> with what <paramref name="readout" /> read of it for its reader's My Tasks.</summary>
    public static MyTaskRow From(TaskRow task, MyTaskReadout readout) =>
        new(task, readout.ProjectId, task.Assignee?.Id == readout.PersonId, readout.IsBack, readout.Owed, readout.AnswerDue);
}
