using Hasana.Domain.Projects;

namespace Hasana.Application.MyWork;

/// <summary>A Status update the person owes for a Delivery project that is due today or late.</summary>
public sealed record TodayStatusUpdate(long ProjectId, string ProjectName, DateOnly DueDate, bool IsLate)
{
    /// <summary>What <paramref name="project" /> owes.</summary>
    public static TodayStatusUpdate From(Project project, StatusOwing owing) => new(project.Id, project.Name, owing.DueDate, owing.IsLate);
}
