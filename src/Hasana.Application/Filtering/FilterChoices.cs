using Hasana.Application.People;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>What the filter builder offers on one page, the archived ones among <paramref name="Projects" /> only where they were picked.</summary>
/// <param name="ProjectPersonIds">The ids of those of <paramref name="People" /> who have to do with the project: its members and whoever a task in it is assigned to; null without a project.</param>
/// <param name="Forms">The Forms the reader may find, those of the projects they may read that take no answers now among them.</param>
public sealed record FilterChoices(
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<FilterChoice> Projects,
    IReadOnlyList<FilterChoice> Sections,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<FilterCustomField> Fields,
    IReadOnlyList<FilterChoice> Forms,
    HashSet<long>? ProjectPersonIds)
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

    /// <summary>What the thing of a <paramref name="type" /> with <paramref name="id" /> is called; null when it is none of these.</summary>
    public string? NameOf(FilterValueType type, long id) => type switch
    {
        FilterValueType.Person => People.FirstOrDefault(person => person.Id == id)?.Name,
        FilterValueType.Team => Teams.FirstOrDefault(team => team.Id == id)?.Name,
        FilterValueType.Project => Projects.FirstOrDefault(project => project.Id == id)?.Name,
        FilterValueType.Section => Sections.FirstOrDefault(section => section.Id == id)?.Name,
        FilterValueType.Tag => Tags.FirstOrDefault(tag => tag.Id == id)?.Name,
        FilterValueType.Form => Forms.FirstOrDefault(form => form.Id == id)?.Name,
        _ => null,
    };
}
