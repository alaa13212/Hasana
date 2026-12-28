using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Domain.Drafts;

namespace Hasana.Infrastructure.Drafts;

/// <summary>Reads and holds what drafts belong to.</summary>
internal interface IDraftPlaces
{
    /// <summary>What each of <paramref name="places" /> belongs to; one the caller may not read, or that is gone, is left out.</summary>
    Task<IReadOnlyDictionary<DraftPlace, DraftItem>> ReadAsync(IReadOnlyCollection<DraftPlace> places, CancellationToken cancellationToken);

    /// <summary>What <paramref name="place" /> belongs to; refuses, such as with <see cref="Refusal.UnknownTask" />, when the caller may not read it.</summary>
    Task<DraftItem> RequireReadAsync(DraftPlace place, CancellationToken cancellationToken);

    /// <summary>Changes the draft in <paramref name="place" />, holding the row that posting its text holds; one whose item is gone is changed holding none. The caller is held before a goal.</summary>
    Task ChangeAsync(DraftPlace place, Func<Task> decide, CancellationToken cancellationToken);
}
