using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>What the filter builder offers on one page.</summary>
public sealed record FilterChoices(
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<FilterChoice> Projects,
    IReadOnlyList<FilterChoice> Sections,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<FilterCustomField> Fields)
{
    /// <summary>The Forms the reader may find, those of the projects they may read that take no answers now among them.</summary>
    public IReadOnlyList<FilterChoice> Forms { get; init; } = [];
}
