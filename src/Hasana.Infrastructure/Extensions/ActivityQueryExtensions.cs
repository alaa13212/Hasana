using System.Linq.Expressions;
using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads items' records of their own changes.</summary>
internal static class ActivityQueryExtensions
{
    /// <summary>The items that an entry shows only to whoever may see them.</summary>
    public static readonly IReadOnlyList<ActivityTarget> CHECKED_TARGETS = [ActivityTarget.Project, ActivityTarget.CustomField, ActivityTarget.Tag, ActivityTarget.Subtask];

    /// <summary>The items that an entry shows to every reader of the task, without the name of one they may not read.</summary>
    public static readonly IReadOnlyList<ActivityTarget> UNCHECKED_TARGETS =
        [ActivityTarget.Task, ActivityTarget.Person, ActivityTarget.Team, ActivityTarget.RelatedTask, ActivityTarget.ReasonTask, ActivityTarget.Form];

    private static readonly ActivityKind[] PROJECT_KINDS = KindsNaming(ActivityTarget.Project);
    private static readonly ActivityKind[] FIELD_KINDS = KindsNaming(ActivityTarget.CustomField);
    private static readonly ActivityKind[] TAG_KINDS = KindsNaming(ActivityTarget.Tag);
    private static readonly ActivityKind[] SUBTASK_KINDS = KindsNaming(ActivityTarget.Subtask);
    private static readonly ActivityKind[] GIVING_KINDS = [.. ActivityKindExtensions.GIVING_KINDS];
    private static readonly ActivityKind[] INTAKE_KINDS = [.. ActivityKindExtensions.INTAKE_KINDS];
    private static readonly ActivityKind[] MAIN_KINDS = [.. ActivityKindExtensions.MAIN_KINDS];
    private static readonly ActivityKind[] REVIEW_KINDS = [.. ActivityKindExtensions.REVIEW_KINDS];

    /// <summary>The names, as entries keep them, of the statuses that no review or decision gives.</summary>
    private static readonly string[] STATUSES_BY_HAND = Enum.GetValues<WorkStatus>().Where(status => !status.IsOnReviewPath()).Select(status => status.ToString()).ToArray();

    private static readonly Expression<Func<TaskActivity, bool>> IS_MAIN =
        entry => MAIN_KINDS.Contains(entry.Kind) || (entry.Kind == ActivityKind.StatusChanged && STATUSES_BY_HAND.Contains(entry.To));

    private static readonly Expression<Func<TaskActivity, bool>> IS_OF_REVIEW = entry => REVIEW_KINDS.Contains(entry.Kind);

    /// <summary>The page of the entries that <paramref name="query" /> asks for, newest first, of at most <paramref name="size" /> unless it is to reach back to a time.</summary>
    public static async Task<ActivityPage<TEntry>> ReadPageAsync<TEntry>(this IQueryable<TEntry> entries, ActivityQuery query, int size, CancellationToken cancellationToken) where TEntry : class, IActivityEntry
    {
        if (query.Before is { } before)
        {
            DateTimeOffset at = before.At.ToUniversalTime();
            entries = entries.Where(entry => entry.At <= at && (entry.At < at || entry.Id < before.EntryId));
        }

        if (query.BackTo is { } backTo)
        {
            DateTimeOffset since = backTo.ToUniversalTime();
            size = Math.Max(size, await entries.Where(entry => entry.At >= since).Take(ActivityQuery.LONGEST_PAGE_SIZE).CountAsync(cancellationToken));
        }

        List<TEntry> read = await entries.OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).Take(size + 1).ToListAsync(cancellationToken);
        return new ActivityPage<TEntry>(read.Take(size).ToList(), read.Count > size);
    }

    /// <summary>Those of the entries of the task with <paramref name="taskId" /> made before the one with <paramref name="entryId" />; all of the task's when that is null.</summary>
    public static IQueryable<TaskActivity> OfTaskBefore(this IQueryable<TaskActivity> entries, long taskId, long? entryId) =>
        entries.Where(entry => entry.TaskId == taskId && (entryId == null || entry.Id < entryId));

    /// <summary>Whether <paramref name="entries" />, all of one task, tell that it was given to a person after it waited in an Intake.</summary>
    public static Task<bool> HaveGivenOutOfIntakeAsync(this IQueryable<TaskActivity> entries, CancellationToken cancellationToken)
    {
        IQueryable<TaskActivity> landings = entries.Where(entry => INTAKE_KINDS.Contains(entry.Kind) && entry.AssigneeId == null && entry.AssigneeTeamId != null);
        return entries.AnyAsync(entry => GIVING_KINDS.Contains(entry.Kind) && landings.Any(landing => landing.Id < entry.Id), cancellationToken);
    }

    /// <summary>Whether the time the task with <paramref name="taskId" /> waited on reviewers or a decider moved its Due date out since <paramref name="since" /> and that move stands.</summary>
    public static async Task<bool> HasWaitingMovedDueDateAsync(this IQueryable<TaskActivity> entries, long taskId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await entries.Where(entry => entry.TaskId == taskId && entry.At >= since && (entry.Kind == ActivityKind.DueDateExtended || entry.Kind == ActivityKind.DueDatePutBack))
            .OrderByDescending(entry => entry.Id)
            .Select(entry => entry.Kind)
            .FirstOrDefaultAsync(cancellationToken) == ActivityKind.DueDateExtended;

    /// <summary>Those of the entries that <paramref name="mode" /> of a task's feed shows.</summary>
    public static IQueryable<TaskActivity> ShownIn(this IQueryable<TaskActivity> entries, FeedMode mode) => mode switch
    {
        FeedMode.Comments => entries.Where(IS_MAIN),
        FeedMode.Reviews => entries.Where(IS_OF_REVIEW),
        FeedMode.All => entries,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "No entries belong to this mode."),
    };

    /// <summary>
    ///     Those of the entries that <paramref name="scope" /> may see: none about a project, a Custom field or a Tag out of its reach. A subtask's entries, deleted ones too, show to whoever reads
    ///     the task in another way than by following below it, else only those of subtasks they may read now.
    /// </summary>
    public static IQueryable<TaskActivity> VisibleTo(this IQueryable<TaskActivity> entries, HasanaDbContext db, ReadScope scope)
    {
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        IQueryable<TaskItem> tasks = db.Tasks.Where(scope.Tasks);
        IQueryable<TaskItem> inOwnRight = tasks.Where(scope.TasksOnlyFromBelow.Not());
        return entries
            .Where(entry => !PROJECT_KINDS.Contains(entry.Kind) || projects.Any(project => project.Id == entry.TargetId))
            .Where(entry => !FIELD_KINDS.Contains(entry.Kind) || db.CustomFields.Any(field => field.Id == entry.TargetId && projects.Any(project => project.Id == field.ProjectId)))
            .Where(entry => !TAG_KINDS.Contains(entry.Kind) || db.Tags.Any(tag => tag.Id == entry.TargetId && tag.Listings.Any(listing => projects.Any(project => project.Id == listing.ProjectId)
                && db.TaskHomes.Any(home => home.ProjectId == listing.ProjectId
                    && (home.TaskId == entry.TaskId || db.TaskAncestors.Any(above => above.TaskId == entry.TaskId && above.AncestorId == home.TaskId))))))
            .Where(entry => !SUBTASK_KINDS.Contains(entry.Kind) || inOwnRight.Any(task => task.Id == entry.TaskId) || tasks.Any(task => task.Id == entry.TargetId));
    }

    private static ActivityKind[] KindsNaming(ActivityTarget target) => Enum.GetValues<ActivityKind>().Where(kind => kind.Target() == target).ToArray();
}
