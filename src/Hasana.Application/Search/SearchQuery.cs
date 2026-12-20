using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>A search as its link holds it: the words, the filter, the place it is limited to and the kind it shows most results of.</summary>
public sealed record SearchQuery(string Text, FilterGroup? Where = null, SearchScope? Scope = null, SearchKind? Kind = null)
{
    /// <summary>Whether the search lists projects only: its filter is of projects.</summary>
    public bool IsProjectsOnly => Where?.Of == FilterOf.Projects;

    /// <summary>Whether the search lists tasks only: it has a filter of tasks or a scope.</summary>
    public bool IsTasksOnly => !IsProjectsOnly && (Where is not null || Scope is not null);

    /// <summary>Whether the search has words, a filter or a scope to search by.</summary>
    public bool IsSearchable => !string.IsNullOrWhiteSpace(Text) || IsTasksOnly || IsProjectsOnly;

    /// <summary>What the search's filter narrows.</summary>
    public FilterOf Of => Where?.Of ?? FilterOf.Tasks;

    /// <summary>The form that runs this search.</summary>
    public SearchForm ToForm() => new() { Text = Text, Where = Where, Scope = Scope, Kind = Kind };
}
