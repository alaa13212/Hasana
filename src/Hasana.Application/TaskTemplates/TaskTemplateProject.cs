using Hasana.Domain.Projects;

namespace Hasana.Application.TaskTemplates;

/// <summary>The project a Task template belongs to, with the team that owns it.</summary>
public sealed record TaskTemplateProject(long Id, string Name, long TeamId, string TeamName)
{
    /// <summary>The project of a Task template, read with its team.</summary>
    public static TaskTemplateProject From(Project project) => new(project.Id, project.Name, project.TeamId, project.Team.Name);
}
