using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.ActivityGrids;

/// <summary>One piece of finished work in a day's list: who finished it, what it was, and the name of its task or project.</summary>
public sealed record FinishedWorkView(FinishedWorkKind Kind, ActorSummary Actor, DateTimeOffset At, string Name)
{
    /// <summary>Where the task or project opens; null for a task of no project the reader may read.</summary>
    public string? Path { get; init; }

    /// <summary>The id of the task; null for work of another kind.</summary>
    public long? TaskId { get; init; }

    /// <summary>The status the task was closed with; null for other kinds.</summary>
    public WorkStatus? Status { get; init; }

    /// <summary>The title of the Status update posted; null for other kinds.</summary>
    public string? UpdateTitle { get; init; }

    /// <summary>The closing <paramref name="entry" /> records, its task and people loaded; <paramref name="pageProjectId" /> is the project whose page shows the task, null for none.</summary>
    public static FinishedWorkView FromClosing(TaskActivity entry, long? pageProjectId)
    {
        WorkStatus status = Enum.Parse<WorkStatus>(entry.To!);
        return new FinishedWorkView(KindOf(entry.Task, status), ActorSummary.OfEntry(entry, isRuleKnown: false), entry.At, entry.Task.Name)
        {
            Path = pageProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, entry.TaskId) : null,
            TaskId = entry.TaskId,
            Status = status,
        };
    }

    /// <summary>The completion or reopening <paramref name="entry" /> records, its project and people loaded.</summary>
    public static FinishedWorkView FromProject(ProjectActivity entry) =>
        new(entry.Kind == ProjectActivityKind.Completed ? FinishedWorkKind.ProjectCompleted : FinishedWorkKind.ProjectReopened, ActorSummary.OfEntry(entry, isRuleKnown: false), entry.At, entry.Project.Name)
        {
            Path = ProjectLink.PathOf(entry.ProjectId),
        };

    /// <summary>The posting of <paramref name="update" />, its project and author loaded.</summary>
    public static FinishedWorkView FromUpdate(StatusUpdate update) =>
        new(FinishedWorkKind.StatusUpdatePosted, ActorSummary.Of(update.Author, Maker.Of(update.AuthorId, update.IsByAgent).Kind), update.PostedAt, update.Project.Name)
        {
            Path = ProjectLink.OverviewPathOf(update.ProjectId),
            UpdateTitle = update.Title,
        };

    private static FinishedWorkKind KindOf(TaskItem task, WorkStatus status) => task.IsMilestone && status != WorkStatus.Rejected ? FinishedWorkKind.MilestoneReached : FinishedWorkKind.TaskClosed;
}
