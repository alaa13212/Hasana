using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>
///     What the columns of a portfolio's table say of a project beside its team, counting only tasks the reader may read: a Backlog has no <c>Milestones</c>,
///     <c>LastStatusUpdateAt</c> or <c>StartDate</c>, and the two task counts are of open tasks the project lists.
/// </summary>
public sealed record PortfolioProjectFacts(
    PersonSummary? Owner,
    MilestoneProgress? Milestones,
    int LateTaskCount,
    DateTimeOffset? LastStatusUpdateAt,
    DateOnly? StartDate,
    int WaitingInIntakeCount)
{
    /// <summary>What the columns say on <paramref name="today" /> of the project <paramref name="counts" /> was counted for.</summary>
    public static PortfolioProjectFacts From(PortfolioProjectCounts counts, DateOnly today)
    {
        MilestoneProgress? milestones = counts.Kind == ProjectKind.Delivery
            ? MilestoneProgress.From(new MilestoneReadout(counts.MilestoneCount, counts.ReachedMilestoneCount, counts.NextMilestone), today)
            : null;
        return new PortfolioProjectFacts(counts.Owner is null ? null : PersonSummary.From(counts.Owner), milestones, counts.LateTaskCount, counts.LastStatusUpdateAt, counts.StartDate, counts.WaitingInIntakeCount);
    }

    /// <summary>What the columns say of <paramref name="project" />, which holds no counts.</summary>
    public static PortfolioProjectFacts From(ProjectSummary project) => new(project.Owner, null, 0, null, project.StartDate, 0);

    /// <summary>What the columns say once <paramref name="edit" /> is made to the project.</summary>
    public PortfolioProjectFacts With(ProjectEditBase edit) => edit switch
    {
        ProjectEditBase.ToOwner named => this with { Owner = named.Owner },
        ProjectEditBase.ToDates dates => this with { StartDate = dates.StartFrom(StartDate) },
        _ => this,
    };
}

/// <summary>What is read and counted for the project with <c>ProjectId</c>, with its Project owner and next Milestone, of the tasks the reader may read.</summary>
public sealed class PortfolioProjectCounts
{
    public long ProjectId { get; init; }

    public ProjectKind Kind { get; init; }

    public DateOnly? StartDate { get; init; }

    public Person? Owner { get; init; }

    public int MilestoneCount { get; init; }

    public int ReachedMilestoneCount { get; init; }

    public TaskItem? NextMilestone { get; init; }

    public int LateTaskCount { get; init; }

    public int WaitingInIntakeCount { get; init; }

    public DateTimeOffset? LastStatusUpdateAt { get; init; }
}
