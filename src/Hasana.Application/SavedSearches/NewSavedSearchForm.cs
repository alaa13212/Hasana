using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.SavedSearches;

namespace Hasana.Application.SavedSearches;

/// <summary>What saving a search asks: its name and what it holds.</summary>
public sealed class NewSavedSearchForm
{
    [RequiredText(Refusal.InvalidSavedSearchName, SavedSearch.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    public SavedSearchContent Content { get; set; } = new();
}
