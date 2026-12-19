namespace Hasana.Application.SavedSearches;

/// <summary>What replacing what a saved search holds asks: the saved search and its new content.</summary>
public sealed class ChangeSavedSearchForm
{
    public long SavedSearchId { get; set; }

    public SavedSearchContent Content { get; set; } = new();
}
