using System.Linq.Expressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tasks;

/// <summary>Who must act next on a task.</summary>
public static class TaskWaits
{
    /// <summary>Whether an open task is Blocked: a finish to start blocking task of it is still open.</summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_BLOCKED = task =>
        task.ClosedAt == null && task.LinksToBlockingTasks.AsQueryable().Any(Dependency.IS_HOLDING);

    /// <summary>Whether an open task is Blocking: an open task waits on it by a finish to start dependency.</summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_BLOCKING = task =>
        task.ClosedAt == null && task.LinksToBlockedTasks.Any(link => link.Type == DependencyType.FinishToStart && link.BlockedTask.ClosedAt == null);

    /// <summary>
    ///     Whether an open task waits on others: it is Blocked, a deliverable of its Work review sits with its reviewers, a Decision request
    ///     waits on its decider, or its Requester has a question to answer. Every other open task is its assignee's move.
    /// </summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WAITING_ON_OTHERS = IS_BLOCKED.Or(task =>
        task.ClosedAt == null
        && (task.IsWithReviewers
            || (task.QuestionAskedById != null && task.Requester != null && task.Requester.DeactivatedAt == null)));
}
