using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.Teams;

/// <summary>A Rule of a project template that names a team.</summary>
public sealed record TeamRuleInTemplate(string Name, string ProjectTemplateName)
{
    /// <summary>Tells of <paramref name="part" />, read with its project template.</summary>
    public static TeamRuleInTemplate From(ProjectTemplatePart part) => new(part.Name, part.ProjectTemplate.Name);
}
