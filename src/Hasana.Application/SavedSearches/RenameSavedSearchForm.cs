using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.SavedSearches;

namespace Hasana.Application.SavedSearches;

/// <summary>What renaming a saved search asks: the saved search and its new name.</summary>
public sealed class RenameSavedSearchForm
{
    public long SavedSearchId { get; set; }

    [RequiredText(Refusal.InvalidSavedSearchName, SavedSearch.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
