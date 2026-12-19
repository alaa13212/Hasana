namespace Hasana.Application.SavedSearches;

/// <summary>What reordering the saved searches asks: the saved search and how many places down the list it moves, or up when negative.</summary>
public sealed class MoveSavedSearchForm
{
    public long SavedSearchId { get; set; }

    public int Places { get; set; }
}
