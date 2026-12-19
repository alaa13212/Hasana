namespace Hasana.Application.SavedSearches;

/// <summary>What looking up a saved search found.</summary>
/// <param name="Search">The latest version of the saved search; null once it is gone.</param>
public sealed record FoundSavedSearch(SavedSearchSummary? Search);
