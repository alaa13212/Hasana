using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>
///     What a project reports at a glance in its portfolio row and as its Overview header: a Delivery project its progress, latest Status update and Target finish,
///     counting top-level tasks; a Backlog its <c>Backlog</c> health.
/// </summary>
public sealed record ProjectHeadline(
    ProjectKind Kind,
    bool IsCompleted,
    int TaskCount,
    int CompletedTaskCount,
    StatusUpdateValue? Status,
    DateOnly? TargetFinish,
    bool IsLate,
    BacklogHealth? Backlog)
{
    /// <summary>The headline of <paramref name="project" /> as <paramref name="readout" /> counts it.</summary>
    public static ProjectHeadline From(Project project, ProjectHeadlineReadout readout) =>
        new(project.Kind, project.IsCompleted, readout.Tally.TaskCount, readout.Tally.CompletedTaskCount, readout.Tally.Status, project.TargetFinish,
            project.IsLateOn(readout.Today), readout.Backlog);
}

/// <summary>What a project's headline is counted from: its tally of tasks, the workspace's today and, for a Backlog, its Backlog health.</summary>
public readonly record struct ProjectHeadlineReadout(ProjectTally Tally, DateOnly Today, BacklogHealth? Backlog);
