using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;

namespace Hasana.Application.Rules;

/// <summary>A project a Rule may add tasks to or make them in.</summary>
/// <param name="Sections">Its sections, in their order.</param>
public sealed record RuleProject(long Id, string Name, IReadOnlyList<RuleSection> Sections) : INamed
{
    /// <summary>The <paramref name="project" /> with its <paramref name="sections" />.</summary>
    public static RuleProject From(INamed project, IEnumerable<Section> sections) => new(project.Id, project.Name, RuleSection.ListOf(sections));

    /// <summary>The project that will be made from <paramref name="template" /> with its <paramref name="sections" />, under the template's name.</summary>
    public static RuleProject From(ProjectTemplate template, IReadOnlyList<RuleSection> sections) => new(ProjectTemplate.NEW_PROJECT_ID, template.Name, sections);
}
