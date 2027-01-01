using System.Linq.Expressions;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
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
    /// <summary>Whether a task is open on the review path with an active Work review.</summary>
    private static readonly Expression<Func<TaskItem, bool>> HAS_ACTIVE_REVIEW =
        task => task.ClosedAt == null && task.Review != null && task.Review.State != ReviewState.Withdrawn && task.Review.State != ReviewState.Approved
                && (task.Status == WorkStatus.InReview || task.Status == WorkStatus.ChangesRequested || task.Status == WorkStatus.AwaitingDecision || task.Status == WorkStatus.ReviewRejected);

    /// <summary>Whether the task is still being added.</summary>
    public bool IsBeingAdded => Id < 0;

    /// <summary>When the task was created; null while it is being added and in a list that does not say.</summary>
    public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>When the task was closed; null while it is open, while its closing is being saved and in a list that does not say.</summary>
    public DateTimeOffset? ClosedAt { get; init; }

    /// <summary>The Likes of the task.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>How many of the Expected deliverables of the task are delivered; none needed without a list and in a list of tasks that does not say.</summary>
    public ExpectedProgress Expected { get; init; }

    /// <summary>How far the Work review of the open task is; none needed without one it waits on or was sent back by.</summary>
    public ReviewProgress ReviewProgress { get; init; }

    /// <summary>Whether the reader owes a verdict, a decision, the answers to a Wizard round or triage on the task; false in a list that does not say.</summary>
    public bool IsYourMove { get; init; }

    /// <summary>The Tags and Custom field values of the task; none in a list that shows neither.</summary>
    public TaskRowFacets Facets { get; init; } = TaskRowFacets.NONE;

    /// <summary>The row of a task that is still being added under <paramref name="name" />, told from the others by <paramref name="id" />, which is below zero.</summary>
    public static TaskRow BeingAdded(long id, string name) => new(id, name, WorkStatus.ToDo, 0);

    /// <summary>The row of the task <paramref name="found" />, with what a search says of every task.</summary>
    public static TaskRow Of(TaskResult found) => new(found.Id, found.Name, found.Status, 0, StatusName: found.StatusName);

    /// <summary>The row of the task <paramref name="waiting" />, with what an Intake says of every task.</summary>
    public static TaskRow Of(IntakeRow waiting) => new(waiting.Id, waiting.Name, waiting.Status, 0, StatusName: waiting.StatusName, IsInIntake: true);

    /// <summary>The row of each task, as the database reads it with <paramref name="queries" />.</summary>
    public static Expression<Func<TaskItem, TaskRow>> ReadWith(TaskRowQueries queries)
    {
        IQueryable<TaskItem> tasks = queries.Tasks;
        IQueryable<TaskItem> toReassign = queries.ToReassign;
        IQueryable<DueDatePause> openPauses = queries.OpenPauses;
        IQueryable<Dependency> holding = queries.Holding;
        IQueryable<ExpectedDeliverable> needed = queries.Expected.Where(ExpectedProgress.IS_NEEDED);
        IQueryable<ExpectedDeliverable> delivered = queries.Expected.Where(ExpectedProgress.IS_DELIVERED);
        Expression<Func<TaskItem, PersonSummary?, bool, bool, bool, TaskRow>> rowOf = (task, assignee, isLate, isInIntake, hasActiveReview) => new TaskRow(task.Id, task.Name, task.Status, tasks.Count(subtask => subtask.ParentId == task.Id),
            assignee, task.Review != null,
            toReassign.Any(left => left.Id == task.Id), task.DueDate, task.OriginalDueDate, task.PushCount, task.ShiftPushCount,
            isLate, task.ClosedAt == null && openPauses.Any(pause => pause.TaskId == task.Id), task.PendingTypeName, task.StartDate,
            holding.Count(dependency => dependency.BlockedTaskId == task.Id), task.IsMilestone, isInIntake, task.AssigneeTeam!.Name)
        {
            CreatedAt = task.CreatedAt,
            ClosedAt = task.ClosedAt,
            Expected = new ExpectedProgress(delivered.Count(item => item.TaskId == task.Id), needed.Count(item => item.TaskId == task.Id)),
            ReviewProgress = new ReviewProgress(hasActiveReview ? task.Review!.ApprovedDeliverableCount : 0, hasActiveReview ? task.Review!.NeededDeliverableCount : 0),
        };
        ParameterExpression row = Expression.Parameter(typeof(TaskItem), "row");
        Expression assignee = Expression.Invoke(PersonSummary.FROM_PERSON_OR_NONE, Expression.Property(row, nameof(TaskItem.Assignee)));
        return Expression.Lambda<Func<TaskItem, TaskRow>>(Expression.Invoke(rowOf, row, assignee, Expression.Invoke(queries.IsLate, row), Expression.Invoke(TaskItem.IS_IN_INTAKE, row), Expression.Invoke(HAS_ACTIVE_REVIEW, row)), row);
    }

    /// <summary>The row with <paramref name="count" /> as how many subtasks it has.</summary>
    public TaskRow Counting(int count) => count == SubtaskCount ? this : this with { SubtaskCount = count };

    /// <summary>The row moved to <paramref name="status" />.</summary>
    public TaskRow MovedTo(WorkStatus status) => this with
    {
        Status = status,
        StatusName = null,
        ClosedAt = status.IsClosed() ? ClosedAt : null,
        IsLate = IsLate && !status.IsClosed(),
        ReviewProgress = !status.IsClosed() && status.IsOnReviewPath() ? ReviewProgress : default,
        IsYourMove = !status.IsClosed() && IsYourMove,
    };

    /// <summary>The row from <paramref name="start" /> to <paramref name="due" />, in place of its own dates.</summary>
    public TaskRow Dated(DateOnly? start, DateOnly? due) => this with { StartDate = start, DueDate = due, IsLate = IsLate && due == DueDate };

    /// <summary>The row assigned to <paramref name="person" />, or to the team named <paramref name="teamName" /> alone.</summary>
    public TaskRow AssignedTo(PersonSummary? person, string? teamName) => this with { Assignee = person, AssigneeTeamName = teamName ?? AssigneeTeamName, IsToReassign = false };

    /// <summary>The row with <paramref name="likes" />, which are read beside it.</summary>
    public TaskRow Liked(LikesView likes) => likes.Count == 0 ? this : this with { Likes = likes };

    /// <summary>The row marked as the reader's move when it is among <paramref name="owedIds" />, the ids of the tasks on which they owe something.</summary>
    public TaskRow MarkedAmong(IReadOnlySet<long> owedIds) => owedIds.Contains(Id) ? this with { IsYourMove = true } : this;

    /// <summary>The row with <paramref name="facets" />, which are read beside it.</summary>
    public TaskRow Showing(TaskRowFacets facets) => this with { Facets = facets };

    /// <summary>The row once the reader, called <paramref name="name" />, gave their Like or took it back, as <paramref name="isLiked" /> says.</summary>
    public TaskRow LikedBy(string name, bool isLiked) => this with { Likes = Likes.With(name, isLiked) };

    /// <summary>The row marked as a milestone, or not.</summary>
    public TaskRow Marked(bool isMilestone) => this with { IsMilestone = isMilestone };

    /// <summary>The row with what differs between <paramref name="before" /> and <paramref name="after" />, its task as its pane showed it.</summary>
    public TaskRow Following(TaskDetail before, TaskDetail after) => this with
    {
        Name = After((before.Name, after.Name), Name),
        Status = After((before.Status, after.Status), Status),
        StatusName = After((before.StatusName, after.StatusName), StatusName),
        SubtaskCount = After((before.Subtasks.Count, after.Subtasks.Count), SubtaskCount),
        Assignee = After((before.Assignee, after.Assignee), Assignee),
        AssigneeTeamName = After((before.AssigneeTeam?.Name, after.AssigneeTeam?.Name), AssigneeTeamName),
        IsReviewed = After((before.Review is not null, after.Review is not null), IsReviewed),
        IsToReassign = After((before.IsToReassign, after.IsToReassign), IsToReassign),
        StartDate = After((before.StartDate, after.StartDate), StartDate),
        DueDate = After((before.DueDate, after.DueDate), DueDate),
        IsLate = After((before.IsLate, after.IsLate), IsLate),
        IsPaused = After((before.Pause is not null, after.Pause is not null), IsPaused),
        IsMilestone = After((before.IsMilestone, after.IsMilestone), IsMilestone),
        IsInIntake = After((before.Triage != default, after.Triage != default), IsInIntake),
        Likes = After((before.Likes, after.Likes), Likes),
        Expected = After((before.Expected.Progress, after.Expected.Progress), Expected),
        ReviewProgress = After((before.ReviewProgress, after.ReviewProgress), ReviewProgress),
        IsYourMove = !after.Status.IsClosed() && (before.IsReviewUnread || after.IsReviewUnread ? IsYourMove : After((before.IsAnswerOwed, after.IsAnswerOwed), IsYourMove)),
        Facets = Facets.Following(before, after),
    };

    /// <summary>The row with what differs between <paramref name="before" /> and <paramref name="after" />, two rows of its task.</summary>
    public TaskRow Following(TaskRow before, TaskRow after) => this with
    {
        Name = After((before.Name, after.Name), Name),
        Status = After((before.Status, after.Status), Status),
        StatusName = After((before.StatusName, after.StatusName), StatusName),
        Assignee = After((before.Assignee, after.Assignee), Assignee),
        AssigneeTeamName = After((before.AssigneeTeamName, after.AssigneeTeamName), AssigneeTeamName),
        IsToReassign = After((before.IsToReassign, after.IsToReassign), IsToReassign),
        StartDate = After((before.StartDate, after.StartDate), StartDate),
        DueDate = After((before.DueDate, after.DueDate), DueDate),
        IsLate = After((before.IsLate, after.IsLate), IsLate),
        IsInIntake = After((before.IsInIntake, after.IsInIntake), IsInIntake),
        ReviewProgress = After((before.ReviewProgress, after.ReviewProgress), ReviewProgress),
        IsYourMove = After((before.IsYourMove, after.IsYourMove), IsYourMove),
        Facets = After((before.Facets, after.Facets), Facets),
    };

    /// <summary>What the task has after <paramref name="change" /> when that differs from what it had before; else <paramref name="own" />.</summary>
    private static T After<T>((T Before, T After) change, T own) => EqualityComparer<T>.Default.Equals(change.Before, change.After) ? own : change.After;
}
