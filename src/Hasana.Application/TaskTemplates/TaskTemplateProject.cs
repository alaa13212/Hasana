using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>The project a Task template belongs to, with the team that owns it and its kind.</summary>
public sealed record TaskTemplateProject(long Id, string Name, long TeamId, string TeamName, ProjectKind Kind)
{
    /// <summary>The project of a Task template, read with its team.</summary>
    public static TaskTemplateProject From(Project project) => new(project.Id, project.Name, project.TeamId, project.Team.Name, project.Kind);

    /// <summary>The project that will be made from <paramref name="template" />, read with its team, under the template's name.</summary>
    public static TaskTemplateProject From(ProjectTemplate template) => new(ProjectTemplate.NEW_PROJECT_ID, template.Name, template.TeamId, template.Team.Name, template.Kind);
}
