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

    /// <summary>The title of the Status update; null for other kinds.</summary>
    public string? UpdateTitle { get; init; }

    /// <summary>What the project's Status update said; null for other kinds.</summary>
    public StatusUpdateValue? Status { get; init; }

    /// <summary>What the goal's Status update said, or the result it closed with; null for other kinds.</summary>
    public GoalStatus? GoalStatus { get; init; }

    /// <summary>The date before a move; null for other kinds.</summary>
    public DateOnly? From { get; init; }

    /// <summary>The date after a move; null for other kinds.</summary>
    public DateOnly? To { get; init; }

    /// <summary>The completion of a task or reaching of a Milestone <paramref name="entry" /> records, its task, Actor and Rule loaded.</summary>
    public static RecentActivityItem FromTask(TaskActivity entry, bool isRuleKnown) =>
        new(entry.Task.IsMilestone ? RecentActivityKind.MilestoneReached : RecentActivityKind.TaskCompleted, entry.Id, ActorSummary.OfEntry(entry, isRuleKnown), entry.At, entry.Task.Name)
        {
            TaskId = entry.TaskId,
        };

    /// <summary>The <paramref name="move" /> of a Milestone, with the Actor and Rule of its entry loaded.</summary>
    public static RecentActivityItem FromMove((ProjectActivity Entry, TaskItem Milestone) move, bool isRuleKnown) =>
        new(RecentActivityKind.MilestoneMoved, move.Entry.Id, ActorSummary.OfEntry(move.Entry, isRuleKnown), move.Entry.At, move.Milestone.Name)
        {
            TaskId = move.Milestone.Id,
            From = move.Entry.FromDate,
            To = move.Entry.ToDate,
        };

    /// <summary>What <paramref name="entry" /> records of its project, which is loaded with the Actor and Rule.</summary>
    public static RecentActivityItem FromProject(ProjectActivity entry, bool isRuleKnown) => new(KindOf(entry.Kind), entry.Id, ActorSummary.OfEntry(entry, isRuleKnown), entry.At, entry.Project.Name)
    {
        Path = ProjectLink.PathOf(entry.ProjectId),
        From = entry.FromDate,
        To = entry.ToDate,
    };

    /// <summary>The posting of <paramref name="update" />, its project and author loaded.</summary>
    public static RecentActivityItem FromUpdate(StatusUpdate update) =>
        new(RecentActivityKind.StatusUpdatePosted, update.Id, ActorSummary.Of(update.Author, Maker.Of(update.AuthorId, update.IsByAgent).Kind), update.PostedAt, update.Project.Name)
        {
            Path = ProjectLink.OverviewPathOf(update.ProjectId),
            UpdateTitle = update.Title,
            Status = update.Value,
        };

    /// <summary>The making or closing of a goal <paramref name="entry" /> records, the goal and Actor loaded.</summary>
    public static RecentActivityItem FromGoal(GoalActivity entry) =>
        new(entry.Kind == GoalActivityKind.Made ? RecentActivityKind.GoalCreated : RecentActivityKind.GoalClosed, entry.Id, ActorSummary.Of(entry.Actor, entry.ActorKind), entry.At, entry.Goal.Name)
        {
            Path = GoalLink.PathOf(entry.GoalId),
            GoalStatus = entry.Status,
        };

    /// <summary>The posting of <paramref name="update" />, its goal and author loaded.</summary>
    public static RecentActivityItem FromGoalUpdate(GoalStatusUpdate update) =>
        new(RecentActivityKind.GoalUpdated, update.Id, ActorSummary.Of(update.Author, ActorKind.Person), update.PostedAt, update.Goal.Name)
        {
            Path = GoalLink.PathOf(update.GoalId),
            UpdateTitle = update.Title,
            GoalStatus = update.Value,
        };

    /// <summary>The line this is the latest of <paramref name="count" /> things in, of tasks in the project called <paramref name="projectName" />, null for a name not to be told.</summary>
    public RecentActivityItem Folding(int count, string? projectName) => this with { Count = count, ProjectName = projectName };

    private static RecentActivityKind KindOf(ProjectActivityKind kind) => kind switch
    {
        ProjectActivityKind.Made => RecentActivityKind.ProjectCreated,
        ProjectActivityKind.Completed => RecentActivityKind.ProjectCompleted,
        ProjectActivityKind.Reopened => RecentActivityKind.ProjectReopened,
        ProjectActivityKind.TargetFinishMoved => RecentActivityKind.TargetFinishMoved,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
