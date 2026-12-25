using Hasana.Application.Filtering;
using Hasana.Application.Rules;

namespace Hasana.Application.Search;

/// <summary>What the people, teams, projects, portfolios, sections, tags, tasks and Forms a search points at are called.</summary>
public sealed record SearchNames(IReadOnlyList<SearchName> Items)
{
    /// <summary>The name of the thing of <paramref name="type" /> with <paramref name="id" />; null when it is gone or may not be read.</summary>
    public string? NameOf(FilterValueType type, long id) => Items.FirstOrDefault(item => item.Type == type && item.Id == id)?.Name;

    /// <summary>These, with the sections and Forms of <paramref name="choices" /> called by the names given there.</summary>
    public SearchNames With(RuleChoices choices) => new([.. choices.Sections.Select(SearchName.Of), .. choices.Forms.Select(SearchName.OfForm), .. Items]);
}
