using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Visibility;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A project template as New project and its team's page list it.</summary>
public sealed record ProjectTemplateSummary(long Id, string Name, ProjectKind Kind, ItemVisibility Visibility, long TeamId, string TeamName)
{
    /// <summary>The summary of a project template, as the database reads it.</summary>
    public static readonly Expression<Func<ProjectTemplate, ProjectTemplateSummary>> FROM_TEMPLATE =
        template => new ProjectTemplateSummary(template.Id, template.Name, template.Kind, template.Visibility, template.TeamId, template.Team.Name)
        {
            Roles = template.Roles.OrderBy(role => role.Position).Select(role => new TemplateRoleAnswer(role.Id, role.Name)).ToList(),
        };

    /// <summary>The Template roles whoever makes a project fills, in order.</summary>
    public IReadOnlyList<TemplateRoleAnswer> Roles { get; init; } = [];
}
