using Hasana.Application.Filtering;

namespace Hasana.Application.Search;

/// <summary>The filter and scope whose names are asked for.</summary>
public sealed class SearchNameForm
{
    public FilterGroup? Where { get; set; }

    public SearchScope? Scope { get; set; }
}
