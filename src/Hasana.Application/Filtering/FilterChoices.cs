using Hasana.Application.People;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>What the filter builder offers on one page.</summary>
/// <param name="Forms">The Forms the reader may find, those of the projects they may read that take no answers now among them.</param>
public sealed record FilterChoices(
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<FilterChoice> Projects,
    IReadOnlyList<FilterChoice> Sections,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<FilterCustomField> Fields,
    IReadOnlyList<FilterChoice> Forms)
{
    /// <summary>These for the conditions of a Rule of a project template: its own sections, tags, Forms and fields, as <paramref name="offered" /> holds them, and no projects.</summary>
    public FilterChoices ForTemplate(RuleChoices offered) => this with
    {
        Projects = [],
        Sections = offered.Sections.Select(FilterChoice.From).ToList(),
        Tags = offered.Tags,
        Forms = offered.Forms,
        Fields = offered.Fields.Select(field => new FilterCustomField(field.Name, field.Kind, field.Options.Select(option => option.Name).ToList())).ToList(),
    };
}
