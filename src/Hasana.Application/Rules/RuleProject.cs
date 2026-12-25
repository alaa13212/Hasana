using Hasana.Domain;
using Hasana.Domain.Projects;

namespace Hasana.Application.Rules;

/// <summary>A project a Rule may add tasks to or make them in.</summary>
/// <param name="Sections">Its sections, in their order.</param>
public sealed record RuleProject(long Id, string Name, IReadOnlyList<RuleSection> Sections) : INamed
{
    /// <summary>The <paramref name="project" /> with its <paramref name="sections" />.</summary>
    public static RuleProject From(INamed project, IEnumerable<Section> sections) => new(project.Id, project.Name, RuleSection.ListOf(sections));
}
