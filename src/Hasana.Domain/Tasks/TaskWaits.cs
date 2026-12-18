using System.Linq.Expressions;

namespace Hasana.Domain.Tasks;

/// <summary>Who must act next on a task.</summary>
public static class TaskWaits
{
    /// <summary>
    ///     Whether an open task waits on others: a deliverable of its Work review sits with its reviewers, a Decision request waits on
    ///     its decider, or its Requester has a question to answer. Every other open task is its assignee's move.
    /// </summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WAITING_ON_OTHERS = task =>
        task.ClosedAt == null
        && (task.IsWithReviewers
            || (task.QuestionAskedById != null && task.Requester != null && task.Requester.DeactivatedAt == null));
}
