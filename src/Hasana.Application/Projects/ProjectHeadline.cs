using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>
///     What a project reports at a glance in its portfolio row and Overview header: a Delivery project its progress, latest Status update and Target finish;
///     a Backlog its open tasks, those completed in the last <c>WindowDays</c> days and its oldest open task's age. Counts skip subtasks, not unreadable tasks.
/// </summary>
public sealed record ProjectHeadline(
    ProjectKind Kind,
    bool IsCompleted,
    int TaskCount,
    int CompletedTaskCount,
    StatusUpdateValue? Status,
    DateOnly? TargetFinish,
    bool IsLate,
    int CompletedInWindowCount,
    int WindowDays,
    int? OldestOpenAgeDays)
{
    /// <summary>How many of the tasks are open.</summary>
    public int OpenTaskCount => TaskCount - CompletedTaskCount;

    /// <summary>The headline of <paramref name="project" /> as <paramref name="readout" /> counts it.</summary>
    public static ProjectHeadline From(Project project, ProjectHeadlineReadout readout)
    {
        ProjectTally tally = readout.Tally;
        HeadlineMoment moment = readout.Moment;
        int? oldestAgeDays = tally.OldestOpenCreatedAt is { } created ? Math.Max(0, (moment.Now - created).Days) : null;
        return new ProjectHeadline(project.Kind, project.IsCompleted, tally.TaskCount, tally.CompletedTaskCount, tally.Status, project.TargetFinish,
            project.IsLateOn(moment.Today), tally.CompletedInWindowCount, moment.WindowDays, oldestAgeDays);
    }
}

/// <summary>What a project's headline is counted from: its tally of tasks and the moment it is counted at.</summary>
public readonly record struct ProjectHeadlineReadout(ProjectTally Tally, HeadlineMoment Moment);
