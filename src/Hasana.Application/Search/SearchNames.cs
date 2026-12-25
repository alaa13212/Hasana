using Hasana.Application.Filtering;
using Hasana.Application.Rules;

namespace Hasana.Application.Search;

/// <summary>What the people, teams, projects, sections and tags a search points at are called.</summary>
public sealed record SearchNames(IReadOnlyList<SearchName> Items)
{
    /// <summary>The name of the thing of <paramref name="type" /> with <paramref name="id" />; null when it is gone or may not be read.</summary>
    public string? NameOf(FilterValueType type, long id) => Items.FirstOrDefault(item => item.Type == type && item.Id == id)?.Name;

    /// <summary>These, with <paramref name="sections" /> called by the names given, which a search cannot know in a project template.</summary>
    public SearchNames With(IEnumerable<RuleSection> sections) => new([.. sections.Select(SearchName.Of), .. Items]);
}
