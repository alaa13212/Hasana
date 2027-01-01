using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>Asks what the people, teams, projects, portfolios, sections and tags a search points at are called, once for each set of filters, scope and number of a Report.</summary>
public sealed class SearchNameLookup(ISearchService searching)
{
    private string? _key;
    private long _version;

    /// <summary>The names last asked for; null while they are asked for and when there are none.</summary>
    public SearchNames? Names { get; private set; }

    /// <summary>Asks for the names of what <paramref name="wanted" /> points at unless it is what was already asked for; true when <see cref="Names" /> then holds them.</summary>
    public async Task<bool> LoadAsync(SearchNameForm wanted)
    {
        string key = $"{string.Join('|', wanted.MoreFilters.Prepend(wanted.Where).Select(FilterAddress.Write))}|{wanted.Scope?.Write()}|{wanted.Report?.Write()}";
        if (key == _key)
            return false;

        _key = key;
        Names = null;
        return await ReadAsync(wanted);
    }

    /// <summary>Asks again for the names of what <paramref name="wanted" /> points at, keeping the ones it has meanwhile.</summary>
    public Task ReloadAsync(SearchNameForm wanted) => ReadAsync(wanted);

    private async Task<bool> ReadAsync(SearchNameForm wanted)
    {
        long version = ++_version;
        if (wanted is { Where: null, MoreFilters.Count: 0, Scope: null, Report: null })
            return false;

        try
        {
            SearchNames names = await searching.NameAsync(wanted, CancellationToken.None);
            if (version != _version)
                return false;

            Names = names;
            return true;
        }
        catch (Exception exception) when (exception.IsUnansweredCall())
        {
            return false;
        }
    }
}
