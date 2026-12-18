using System.Linq.Expressions;

namespace Hasana.Domain.Tasks;

/// <summary>Who must act next on a task.</summary>
public static class TaskWaits
{
    /// <summary>
    ///     Whether an open task waits on others: on the reviewers of its Work review or the decider of a Decision request with nothing
    ///     back with the assignee, or on its Requester to answer a question. Every other open task is its assignee's move.
    /// </summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WAITING_ON_OTHERS = task =>
        task.ClosedAt == null
        && (task.DuePauses.Any(pause => pause.ResumedAt == null)
            || (task.QuestionAskedById != null && task.Requester != null && task.Requester.DeactivatedAt == null));
}
