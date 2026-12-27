using Hasana.Application.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>A dated Milestone of a project a portfolio lists, as the portfolio's timeline shows it.</summary>
public sealed record PortfolioMilestone(long ProjectId, MilestoneView Milestone)
{
    /// <summary>The Milestones of <paramref name="milestones" />, late while open past their date on <paramref name="today" />.</summary>
    public static IReadOnlyList<PortfolioMilestone> ListOf(IEnumerable<TaskItem> milestones, DateOnly today) =>
        milestones.Select(milestone => new PortfolioMilestone(milestone.ProjectId, MilestoneView.From(milestone, today))).ToList();
}
