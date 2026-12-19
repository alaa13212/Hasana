using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.SavedSearches;

[RemoteService]
public interface ISavedSearchService
{
    /// <summary>The caller's own saved searches in the order they dragged them; none for an agent.</summary>
    Task<IReadOnlyList<SavedSearchListing>> GetSavedSearchesAsync(CancellationToken cancellationToken);

    /// <summary>The latest version of any saved search, whoever owns it; none once it is gone.</summary>
    Task<FoundSavedSearch> GetSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves a search at the end of the caller's saved searches, telling nobody and recording nothing, and returns its id. The same
    ///     name may be used again. Refuses with <see cref="Refusal.InvalidSavedSearchName" />, <see cref="Refusal.SearchTooLong" />,
    ///     <see cref="Refusal.InvalidFilter" /> or <see cref="Refusal.EmptySavedSearch" /> (no words, filter or scope), and for an agent with <see cref="Refusal.UnknownSavedSearch" />.
    /// </summary>
    Task<long> SaveSearchAsync(NewSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Replaces the words, filter and scope of one of the caller's saved searches. Refuses with <see cref="Refusal.UnknownSavedSearch" /> and as <see cref="SaveSearchAsync" /> does.</summary>
    Task ChangeSavedSearchAsync(ChangeSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Renames one of the caller's saved searches. Refuses with <see cref="Refusal.UnknownSavedSearch" /> or <see cref="Refusal.InvalidSavedSearchName" />.</summary>
    Task RenameSavedSearchAsync(RenameSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Moves one of the caller's saved searches by some places, stopping at either end. Refuses with <see cref="Refusal.UnknownSavedSearch" />.</summary>
    Task MoveSavedSearchAsync(MoveSavedSearchForm form, CancellationToken cancellationToken);

    /// <summary>Deletes one of the caller's saved searches. Refuses with <see cref="Refusal.UnknownSavedSearch" />.</summary>
    Task DeleteSavedSearchAsync(long savedSearchId, CancellationToken cancellationToken);
}
