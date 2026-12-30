using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.SavedSearches;

[RemoteService]
public interface ISavedSearchService
{
    /// <summary>The caller's own saved searches in the order they dragged them; none for an agent.</summary>
    [SecretAnswer]
    Task<IReadOnlyList<SavedSearchListing>> GetSavedSearchesAsync(CancellationToken cancellationToken);

    /// <summary>The latest version of the saved search whose link has <paramref name="linkKey" />, whoever owns it; none once it is gone.</summary>
    [SecretAnswer]
    Task<FoundSavedSearch> GetSavedSearchAsync(Guid linkKey, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves a search at the end of the caller's saved searches, telling nobody and recording nothing, and returns it as listed. The same
    ///     name may be used again. Refuses with <see cref="Refusal.InvalidSavedSearchName" />, <see cref="Refusal.SearchTooLong" />,
    ///     <see cref="Refusal.InvalidFilter" />, <see cref="Refusal.ReportNumberNotShown" /> or <see cref="Refusal.EmptySavedSearch" /> (no words, filter, scope or number of a Report), and for an agent with <see cref="Refusal.UnknownSavedSearch" />.
    /// </summary>
    [SecretAnswer]
    Task<SavedSearchListing> SaveSearchAsync(NewSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Replaces what one of the caller's saved searches asks. Refuses with <see cref="Refusal.UnknownSavedSearch" /> and as <see cref="SaveSearchAsync" /> does.</summary>
    Task ChangeSavedSearchAsync(ChangeSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Renames one of the caller's saved searches. Refuses with <see cref="Refusal.UnknownSavedSearch" /> or <see cref="Refusal.InvalidSavedSearchName" />.</summary>
    Task RenameSavedSearchAsync(RenameSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Moves one of the caller's saved searches by some places, stopping at either end. Refuses with <see cref="Refusal.UnknownSavedSearch" />.</summary>
    Task MoveSavedSearchAsync(MoveSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Deletes one of the caller's saved searches. Refuses with <see cref="Refusal.UnknownSavedSearch" />.</summary>
    Task DeleteSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken);
}
