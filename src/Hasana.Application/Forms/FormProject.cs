using Hasana.Domain.Projects;

namespace Hasana.Application.Forms;

/// <summary>The project a Form belongs to, with the team that owns it, and whether its open Forms take answers.</summary>
public sealed record FormProject(long Id, string Name, string TeamName, bool IsTakingAnswers)
{
    /// <summary>The id of the team that owns it.</summary>
    public long TeamId { get; init; }

    /// <summary>The project of a Form, read with its team.</summary>
    public static FormProject From(Project project) => new(project.Id, project.Name, project.Team.Name, project.IsTakingFormAnswers) { TeamId = project.TeamId };
}
