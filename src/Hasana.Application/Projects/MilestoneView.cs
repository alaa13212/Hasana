using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A Milestone as a project's Overview lists it, with its plain date; null while it has none.</summary>
public sealed record MilestoneView(long TaskId, string Name, DateOnly? Date, bool IsReached, bool IsLate)
{
    /// <summary>The view of <paramref name="milestone" />, late while open past its date on <paramref name="today" />.</summary>
    public static MilestoneView From(TaskItem milestone, DateOnly today) =>
        new(milestone.Id, milestone.Name, milestone.DueDate, milestone.IsReachedMilestone, !milestone.IsClosed && milestone.DueDate < today);
}
