using System.Linq.Expressions;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as a list shows it: its name, status, how many subtasks it has, who it is assigned to, if anyone, the name of the team it is assigned to, if any, whether it has a review, whether it awaits reassignment, its dates, how many open tasks it waits on by finish to start, and whether it waits in an Intake.</summary>
public sealed record TaskRow(
    long Id,
    string Name,
    WorkStatus Status,
    int SubtaskCount,
    PersonSummary? Assignee = null,
    bool IsReviewed = false,
    bool IsToReassign = false,
    DateOnly? DueDate = null,
    DateOnly? OriginalDueDate = null,
    int PushCount = 0,
    int ShiftPushCount = 0,
    bool IsLate = false,
    bool IsPaused = false,
    string? StatusName = null,
    DateOnly? StartDate = null,
    int OpenBlockingCount = 0,
    bool IsMilestone = false,
    bool IsInIntake = false,
    string? AssigneeTeamName = null)
{
    /// <summary>The Likes of the task.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>The row of each task, as the database reads it with <paramref name="queries" />.</summary>
    public static Expression<Func<TaskItem, TaskRow>> ReadWith(TaskRowQueries queries)
    {
        IQueryable<TaskItem> tasks = queries.Tasks;
        IQueryable<TaskItem> toReassign = queries.ToReassign;
        IQueryable<TaskItem> late = queries.Late;
        IQueryable<DueDatePause> openPauses = queries.OpenPauses;
        IQueryable<Dependency> holding = queries.Holding;
        Expression<Func<TaskItem, PersonSummary?, bool, TaskRow>> rowOf = (task, assignee, isInIntake) => new TaskRow(task.Id, task.Name, task.Status, tasks.Count(subtask => subtask.ParentId == task.Id),
            assignee, task.Review != null,
            toReassign.Any(left => left.Id == task.Id), task.DueDate, task.OriginalDueDate, task.PushCount, task.ShiftPushCount,
            late.Any(item => item.Id == task.Id),
            task.ClosedAt == null && openPauses.Any(pause => pause.TaskId == task.Id), task.PendingTypeName, task.StartDate,
            holding.Count(dependency => dependency.BlockedTaskId == task.Id), task.IsMilestone, isInIntake, task.AssigneeTeam!.Name);
        ParameterExpression row = Expression.Parameter(typeof(TaskItem), "row");
        Expression assignee = Expression.Invoke(PersonSummary.FROM_PERSON_OR_NONE, Expression.Property(row, nameof(TaskItem.Assignee)));
        return Expression.Lambda<Func<TaskItem, TaskRow>>(Expression.Invoke(rowOf, row, assignee, Expression.Invoke(TaskItem.IS_IN_INTAKE, row)), row);
    }

    /// <summary>The row with <paramref name="count" /> as how many subtasks it has.</summary>
    public TaskRow Counting(int count) => count == SubtaskCount ? this : this with { SubtaskCount = count };

    /// <summary>The row with <paramref name="likes" />, which are read beside it.</summary>
    public TaskRow Liked(LikesView likes) => likes.Count == 0 ? this : this with { Likes = likes };
}
