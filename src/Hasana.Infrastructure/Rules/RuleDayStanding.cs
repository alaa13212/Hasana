using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

/// <summary>Since when an open task has stood as it does for the Rules that wait for days counted from its dates.</summary>
internal sealed class RuleDayStanding
{
    private static readonly ActivityKind[] MOVES_OF_DUE_DATE =
        [ActivityKind.DueDateChanged, ActivityKind.DueDateShifted, ActivityKind.DueDateShiftedByLink, ActivityKind.DueDateExtended, ActivityKind.MilestoneDateChanged];

    private static readonly ActivityKind[] KINDS =
        [.. MOVES_OF_DUE_DATE, ActivityKind.StartDateChanged, ActivityKind.RequestedDateChanged, ActivityKind.HomeAdded, ActivityKind.TaskRestored, ActivityKind.ImportedFromAsana];

    private readonly DateTimeOffset _createdAt;
    private readonly DateTimeOffset? _resumedAt;
    private readonly Dictionary<long, DateTimeOffset> _reopenedProjects;
    private readonly List<TaskMoment> _moments;

    private RuleDayStanding(DateTimeOffset createdAt, DateTimeOffset? resumedAt, Dictionary<long, DateTimeOffset> reopenedProjects, List<TaskMoment> moments)
    {
        _createdAt = createdAt;
        _resumedAt = resumedAt;
        _reopenedProjects = reopenedProjects;
        _moments = moments;
    }

    public static async Task<RuleDayStanding> ReadAsync(HasanaDbContext db, TaskItem task, CancellationToken cancellationToken)
    {
        long taskId = task.Id;
        List<TaskMoment> moments = await db.TaskActivities
            .Where(entry => entry.Kind == ActivityKind.HomeAdded && db.TaskAncestors.Any(above => above.TaskId == taskId && above.AncestorId == entry.TaskId)
                                                                 && !db.TaskHomes.Any(home => home.TaskId == taskId && home.ProjectId == entry.TargetId)
                            || entry.TaskId == taskId && (KINDS.Contains(entry.Kind)
                                                       || entry.Kind == ActivityKind.StatusChanged && WorkStatusExtensions.CLOSED_NAMES.Contains(entry.From!) && !WorkStatusExtensions.CLOSED_NAMES.Contains(entry.To!)))
            .GroupBy(entry => new { entry.Kind, entry.TargetId })
            .Select(entries => new TaskMoment(entries.Key.Kind, entries.Key.TargetId, entries.Max(entry => entry.At))).ToListAsync(cancellationToken);
        DateTimeOffset? resumedAt = await db.DueDatePauses.Where(pause => pause.TaskId == taskId).MaxAsync(pause => pause.ResumedAt, cancellationToken);
        IQueryable<TaskListing> listings = db.TaskListings();
        Dictionary<long, DateTimeOffset> reopened = await db.ProjectActivities
            .Where(entry => entry.Kind == ProjectActivityKind.Reopened && listings.Any(listing => listing.TaskId == taskId && listing.ProjectId == entry.ProjectId))
            .GroupBy(entry => entry.ProjectId)
            .Select(entries => new { ProjectId = entries.Key, At = entries.Max(entry => entry.At) }).ToDictionaryAsync(entry => entry.ProjectId, entry => entry.At, cancellationToken);
        return new RuleDayStanding(task.CreatedAt, resumedAt, reopened, moments);
    }

    /// <summary>Since when <paramref name="rule" /> ran in its project while the task was open there with the date it has.</summary>
    public DateTimeOffset SinceFor(Rule rule) =>
        _moments.Where(moment => Concerns(moment, rule)).Select(moment => moment.At)
            .Append(rule.WaitsSince).Append(_createdAt)
            .Append(_reopenedProjects.GetValueOrDefault(rule.ProjectId))
            .Append(rule.TriggerDate == RuleDate.Due ? _resumedAt.GetValueOrDefault() : default)
            .Max();

    private static bool Concerns(TaskMoment moment, Rule rule) => moment.Kind switch
    {
        ActivityKind.HomeAdded => moment.TargetId == rule.ProjectId,
        ActivityKind.StartDateChanged => rule.TriggerDate == RuleDate.Start,
        ActivityKind.RequestedDateChanged => rule.TriggerDate == RuleDate.Requested,
        _ => !MOVES_OF_DUE_DATE.Contains(moment.Kind) || rule.TriggerDate == RuleDate.Due,
    };

    /// <summary>The last time an entry of <paramref name="Kind" /> about the target with <paramref name="TargetId" /> was recorded.</summary>
    private readonly record struct TaskMoment(ActivityKind Kind, long? TargetId, DateTimeOffset At);
}
