using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>A section the Rules of a project or a person may name.</summary>
public sealed record RuleSection(long Id, string Name) : INamed
{
    /// <summary>The section as the database reads it.</summary>
    public static readonly Expression<Func<Section, RuleSection>> FROM_SECTION = section => new RuleSection(section.Id, section.Name);

    /// <summary>A person's own section as the database reads it.</summary>
    public static readonly Expression<Func<MyTaskSection, RuleSection>> FROM_MY_SECTION = section => new RuleSection(section.Id, section.Name);

    private static readonly Func<Section, RuleSection> SECTION_OF = FROM_SECTION.Compile();

    /// <summary>The choices of <paramref name="sections" />, in the same order.</summary>
    public static IReadOnlyList<RuleSection> ListOf(IEnumerable<Section> sections) => sections.Select(SECTION_OF).ToList();

    /// <summary>The choices of the sections of <paramref name="template" />, in their order.</summary>
    public static IReadOnlyList<RuleSection> ListOf(ProjectTemplate template) => template.Sections.OrderBy(section => section.Position).Select(section => new RuleSection(section.Id, section.Name)).ToList();
}
