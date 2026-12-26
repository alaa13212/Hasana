using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.HomePages;

/// <summary>What someone did, and when: the latest of <c>Count</c> things of one kind folded into a line.</summary>
/// <param name="EntryId">Tells it from others of its kind.</param>
/// <param name="Name">The name of the task, project or goal.</param>
public sealed record RecentActivityItem(RecentActivityKind Kind, long EntryId, ActorSummary Actor, DateTimeOffset At, string Name)
{
    /// <summary>How many things the line holds.</summary>
    public int Count { get; init; } = 1;

    /// <summary>The id of the task; null for a project or a goal.</summary>
    public long? TaskId { get; init; }

    /// <summary>Where the project or goal opens; null for a task.</summary>
    public string? Path { get; init; }

    /// <summary>The name of the project the task is in; null when the reader may not read it, and for a project or a goal.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The title of the project's Status update; null for other kinds.</summary>
    public string? UpdateTitle { get; init; }

    /// <summary>What the project's Status update said; null for other kinds.</summary>
    public StatusUpdateValue? Status { get; init; }

    /// <summary>What the goal's Status update said, or the result it closed with; null for other kinds.</summary>
    public GoalStatus? GoalStatus { get; init; }

    /// <summary>The date before a move, or before the first of an Actor's moves of it in a day; null for other kinds.</summary>
    public DateOnly? From { get; init; }

    /// <summary>The date after a move; null for other kinds.</summary>
    public DateOnly? To { get; init; }

    /// <summary>The completion of a task or reaching of a Milestone <paramref name="entry" /> records, its task, Actor and Rule loaded, as the latest of what <paramref name="readout" /> counts.</summary>
    public static RecentActivityItem FromTask(TaskActivity entry, RecentActivityReadout readout) =>
        new(entry.Task.IsMilestone ? RecentActivityKind.MilestoneReached : RecentActivityKind.TaskCompleted, entry.Id, ActorSummary.OfEntry(entry, readout.IsRuleKnown), entry.At, entry.Task.Name)
        {
            Count = readout.Count,
            TaskId = entry.TaskId,
            ProjectName = readout.ProjectName,
        };

    /// <summary>The <paramref name="move" /> of a Milestone, with the Actor and Rule of its entry loaded, as the latest of what <paramref name="readout" /> counts.</summary>
    public static RecentActivityItem FromMove((ProjectActivity Entry, TaskItem Milestone) move, RecentActivityReadout readout) =>
        new(RecentActivityKind.MilestoneMoved, move.Entry.Id, ActorSummary.OfEntry(move.Entry, readout.IsRuleKnown), move.Entry.At, move.Milestone.Name)
        {
            Count = readout.Count,
            TaskId = move.Milestone.Id,
            ProjectName = readout.ProjectName,
            From = readout.MovedFrom,
            To = move.Entry.ToDate,
        };

    /// <summary>What <paramref name="entry" /> records of its project, which is loaded with the Actor and Rule, as the latest of what <paramref name="readout" /> counts.</summary>
    public static RecentActivityItem FromProject(ProjectActivity entry, RecentActivityReadout readout) => new(KindOf(entry.Kind), entry.Id, ActorSummary.OfEntry(entry, readout.IsRuleKnown), entry.At, entry.Project.Name)
    {
        Count = readout.Count,
        Path = ProjectLink.PathOf(entry.ProjectId),
        From = readout.MovedFrom,
        To = entry.ToDate,
    };

    /// <summary>The posting of <paramref name="update" />, its project and author loaded, as the latest of <paramref name="count" />.</summary>
    public static RecentActivityItem FromUpdate(StatusUpdate update, int count) =>
        new(RecentActivityKind.StatusUpdatePosted, update.Id, ActorSummary.Of(update.Author, Maker.Of(update.AuthorId, update.IsByAgent).Kind), update.PostedAt, update.Project.Name)
        {
            Count = count,
            Path = ProjectLink.OverviewPathOf(update.ProjectId),
            UpdateTitle = update.Title,
            Status = update.Value,
        };

    /// <summary>The making or closing of a goal <paramref name="entry" /> records, the goal and Actor loaded, as the latest of <paramref name="count" />.</summary>
    public static RecentActivityItem FromGoal(GoalActivity entry, int count) =>
        new(entry.Kind == GoalActivityKind.Made ? RecentActivityKind.GoalCreated : RecentActivityKind.GoalClosed, entry.Id, ActorSummary.Of(entry.Actor, entry.ActorKind), entry.At, entry.Goal.Name)
        {
            Count = count,
            Path = GoalLink.PathOf(entry.GoalId),
            GoalStatus = entry.Status,
        };

    /// <summary>The posting of <paramref name="update" />, its goal and author loaded, as the latest of <paramref name="count" />.</summary>
    public static RecentActivityItem FromGoalUpdate(GoalStatusUpdate update, int count) =>
        new(RecentActivityKind.GoalUpdated, update.Id, ActorSummary.Of(update.Author, ActorKind.Person), update.PostedAt, update.Goal.Name)
        {
            Count = count,
            Path = GoalLink.PathOf(update.GoalId),
            GoalStatus = update.Value,
        };

    private static RecentActivityKind KindOf(ProjectActivityKind kind) => kind switch
    {
        ProjectActivityKind.Made => RecentActivityKind.ProjectCreated,
        ProjectActivityKind.Completed => RecentActivityKind.ProjectCompleted,
        ProjectActivityKind.Reopened => RecentActivityKind.ProjectReopened,
        ProjectActivityKind.TargetFinishMoved => RecentActivityKind.TargetFinishMoved,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
