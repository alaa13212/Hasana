using Hasana.Application.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>
///     What a project reports at a glance in its portfolio row and as its Overview header: a Delivery project its progress, status and Target finish,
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
    /// <summary>Whether the project is open though its latest Status update is a Complete one, which leaves it without a status until the next.</summary>
    public bool HasNoStatusSinceReopening { get; init; }

    /// <summary>Whether a Status update is past its due day.</summary>
    public bool IsStatusLate { get; init; }

    /// <summary>The headline of <paramref name="project" /> as <paramref name="readout" /> counts it.</summary>
    public static ProjectHeadline From(Project project, ProjectHeadlineReadout readout) =>
        new(project.Kind, project.IsCompleted, readout.Tally.TaskCount, readout.Tally.CompletedTaskCount, readout.Status.Status, project.TargetFinish,
            project.IsLateOn(readout.Today), readout.Backlog)
        {
            HasNoStatusSinceReopening = readout.Status.HasNoneSinceReopening,
            IsStatusLate = readout.Status.IsLate,
        };

    /// <summary>The headline of <paramref name="project" />, a Backlog's without its Backlog health.</summary>
    public static ProjectHeadline From(ProjectSummary project) =>
        new(project.Kind, project.IsCompleted, project.Tally?.TaskCount ?? 0, project.Tally?.CompletedTaskCount ?? 0, project.Status, project.TargetFinish, project.IsLate, null)
        {
            HasNoStatusSinceReopening = project.HasNoStatusSinceReopening,
            IsStatusLate = project.IsStatusLate,
        };

    /// <summary>Whether a portfolio counts the project by <paramref name="standing" />.</summary>
    public bool IsCountedAs(PortfolioStanding standing) => standing switch
    {
        PortfolioStanding.OnTrack => Status == StatusUpdateValue.OnTrack,
        PortfolioStanding.AtRisk => Status == StatusUpdateValue.AtRisk,
        PortfolioStanding.OffTrack => Status == StatusUpdateValue.OffTrack,
        PortfolioStanding.OnHold => Status == StatusUpdateValue.OnHold,
        PortfolioStanding.Ended => Status is StatusUpdateValue.Complete or StatusUpdateValue.Dropped,
        PortfolioStanding.Unsaid => Kind == ProjectKind.Delivery && Status is null,
        _ => IsLate,
    };

    /// <summary>The headline once <paramref name="edit" /> is made.</summary>
    public ProjectHeadline With(ProjectEditBase edit) => edit switch
    {
        ProjectEditBase.ToStatus said => this with
        {
            Status = said.Status,
            HasNoStatusSinceReopening = false,
            IsStatusLate = false,
            IsCompleted = said.Status == StatusUpdateValue.Complete,
            IsLate = said.Status != StatusUpdateValue.Complete && IsLate,
        },
        ProjectEditBase.ToDates dates => this with { TargetFinish = dates.TargetFinishFrom(TargetFinish), IsLate = !IsCompleted && dates.TargetFinishFrom(TargetFinish) < dates.Today },
        _ => this,
    };

    /// <summary>The headline of a completed project that is open again, which a Complete update gives no status.</summary>
    public ProjectHeadline Reopened() =>
        Status == StatusUpdateValue.Complete ? this with { IsCompleted = false, Status = null, HasNoStatusSinceReopening = true } : this with { IsCompleted = false };
}

/// <summary>What a project's headline is counted from: its tally of tasks, what its Status updates say, the workspace's today and, for a Backlog, its Backlog health.</summary>
public readonly record struct ProjectHeadlineReadout(ProjectTally Tally, ProjectStatusReadout Status, DateOnly Today, BacklogHealth? Backlog);
