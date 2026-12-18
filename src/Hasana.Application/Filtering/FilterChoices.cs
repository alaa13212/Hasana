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
    IReadOnlyList<FilterCustomField> Fields);
