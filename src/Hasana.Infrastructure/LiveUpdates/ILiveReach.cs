using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Finds which live-update items a change reaches and publishes them once its transaction commits.</summary>
internal interface ILiveReach
{
    /// <summary>Finds the items that the pending entity changes in <paramref name="db" /> reach.</summary>
    Task<IReadOnlyList<LiveItem>> ReachOfSaveAsync(HasanaDbContext db, CancellationToken cancellationToken);

    /// <summary>Finds the project list and private project items that a membership or tree change on <paramref name="teamId" /> reaches.</summary>
    Task<IReadOnlyList<LiveItem>> ReachOfTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="items" /> for the open transaction on <paramref name="db" />, or publishes them now when none is open.</summary>
    void Record(HasanaDbContext db, IEnumerable<LiveItem> items);

    /// <summary>Drops any items buffered for an uncommitted transaction.</summary>
    void Clear();

    /// <summary>Publishes the items buffered for the transaction that just committed, and clears the buffer.</summary>
    void PublishCommitted();
}
