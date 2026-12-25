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
        task.ClosedAt == null && task.LinksToBlockedTasks.AsQueryable().Where(Dependency.IS_FINISH_TO_START).Any(link => link.BlockedTask.ClosedAt == null);

    /// <summary>Whether a task's Requester, still active, has a question to answer.</summary>
    public static readonly Expression<Func<TaskItem, bool>> HAS_QUESTION_FOR_REQUESTER = task =>
        (task.QuestionAskedById != null || task.QuestionAskedByTeamId != null) && task.Requester != null && task.Requester.DeactivatedAt == null;

    /// <summary>
    ///     Whether an open task waits on a person: a deliverable of its Work review sits with its reviewers, a Decision request waits on
    ///     its decider, or its Requester has a question to answer.
    /// </summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WAITING_ON_A_PERSON =
        HAS_QUESTION_FOR_REQUESTER.Or(task => task.IsWithReviewers).And(task => task.ClosedAt == null);

    /// <summary>
    ///     Whether an open task waits on others: it is Blocked, a deliverable of its Work review sits with its reviewers, a Decision request
    ///     waits on its decider, or its Requester has a question to answer. Every other open task is its assignee's move.
    /// </summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WAITING_ON_OTHERS = IS_BLOCKED.Or(IS_WAITING_ON_A_PERSON);
}
