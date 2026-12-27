using Hasana.Application.Refusals;
using Hasana.Application.Search;

namespace Hasana.Server.Client.Components;

/// <summary>What the words typed in the search box find, listed under it to open at once, and the line the next Enter follows.</summary>
public sealed class SearchFinds(ISearchService searching)
{
    /// <summary>How many tasks of one place are listed at most.</summary>
    private const int MOST_TASKS = 8;

    private long _version;

    /// <summary>The words <see cref="Items" /> are found by; null while nothing is listed.</summary>
    public string? Words { get; private set; }

    public IReadOnlyList<FoundItem> Items { get; private set; } = [];

    /// <summary>What the tasks listed are when nothing is what the words ask for; null when they are.</summary>
    public NearMatch? Near { get; private set; }

    /// <summary>Whether the words found nothing of any kind, not even something near.</summary>
    public bool IsNothing { get; private set; }

    /// <summary>The index of the item the next Enter opens; -1 for all the results.</summary>
    public int Highlighted { get; private set; } = -1;

    /// <summary>The item the next Enter opens; null for all the results.</summary>
    public FoundItem? HighlightedItem => Words is not null && Highlighted >= 0 ? Items[Highlighted] : null;

    /// <summary>Finds <paramref name="words" /> within <paramref name="scope" /> and lists it, unless other words were typed meanwhile.</summary>
    public async Task LoadAsync(string words, SearchScope? scope)
    {
        long version = ++_version;
        SearchResults found;
        try
        {
            found = await searching.SearchAsync(new SearchForm { Text = words, Scope = scope, Count = MOST_TASKS, ShouldGuide = true }, CancellationToken.None);
        }
        catch (RefusedException)
        {
            found = SearchResults.Empty;
        }

        if (version != _version)
            return;

        Items = FoundItem.ListOf(found, words);
        Near = found.Near;
        IsNothing = found.IsEmpty;
        Words = words;
        Highlighted = -1;
    }

    /// <summary>Highlights the next line, or the one before when <paramref name="isUp" />.</summary>
    public void Move(bool isUp) => Highlighted = isUp ? Math.Max(Highlighted - 1, -1) : Math.Min(Highlighted + 1, Items.Count - 1);

    /// <summary>Lists nothing, and drops any answer still on its way.</summary>
    public void Clear()
    {
        _version++;
        Words = null;
        Items = [];
        Near = null;
        IsNothing = false;
        Highlighted = -1;
    }
}
