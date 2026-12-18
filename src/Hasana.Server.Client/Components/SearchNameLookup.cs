using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Search;

namespace Hasana.Server.Client.Components;

/// <summary>Asks what the people, teams, projects, sections and tags a search points at are called, once for each filter and scope.</summary>
public sealed class SearchNameLookup(ISearchService searching)
{
    private string? _key;
    private long _version;

    /// <summary>The names of the filter and scope last asked for; null while they are asked for and when there are none.</summary>
    public SearchNames? Names { get; private set; }

    /// <summary>Asks for the names of <paramref name="where" /> and <paramref name="scope" /> unless they are the ones already asked for; true when <see cref="Names" /> then holds them.</summary>
    public async Task<bool> LoadAsync(FilterGroup? where, SearchScope? scope)
    {
        string key = $"{FilterAddress.Write(where)}|{scope?.Write()}";
        if (key == _key)
            return false;

        _key = key;
        Names = null;
        long version = ++_version;
        if (where is null && scope is null)
            return false;

        try
        {
            SearchNames names = await searching.NameAsync(new SearchNameForm { Where = where, Scope = scope }, CancellationToken.None);
            if (version != _version)
                return false;

            Names = names;
            return true;
        }
        catch (RefusedException)
        {
            return false;
        }
    }
}
