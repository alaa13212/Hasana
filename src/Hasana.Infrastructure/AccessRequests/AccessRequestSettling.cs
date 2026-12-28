using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class AccessRequestSettling(HasanaDbContext db, IVisibility visibility, TimeProvider clock) : IAccessRequestSettling
{
    private IReadOnlyList<long> _grown = [];
    private bool _isEveryoneGrown;

    public async Task SettleItemAsync(AccessItem item, CancellationToken cancellationToken) =>
        await CloseAsync(await Open().Where(AccessRequest.AskingFor(item)).ToListAsync(cancellationToken), cancellationToken);

    public async Task SettleMemberAsync(long personId, AccessItem item, CancellationToken cancellationToken) =>
        await CloseAsync(await Open().Where(request => request.RequesterId == personId).Where(AccessRequest.AskingFor(item)).ToListAsync(cancellationToken), cancellationToken);

    public async Task SettleAllOfAsync(long personId, CancellationToken cancellationToken) =>
        await CloseAsync(await Open().Where(request => request.RequesterId == personId).ToListAsync(cancellationToken), cancellationToken);

    public void Note()
    {
        _grown = db.ChangeTracker.TrackedEntries<TeamMembership>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity.PersonId)
            .Concat(db.ChangeTracker.TrackedEntries<Person>()
                .Where(entry => entry.State == EntityState.Modified && entry.Entity.IsWorkspaceAdmin && entry.Property(person => person.IsWorkspaceAdmin).IsModified)
                .Select(entry => entry.Entity.Id))
            .Distinct()
            .ToList();
        _isEveryoneGrown = db.ChangeTracker.TrackedEntries<Team>().Any(entry => entry.State == EntityState.Modified && entry.Property(team => team.ParentId).IsModified);
    }

    public async Task<bool> SettleNotedAsync(CancellationToken cancellationToken)
    {
        if (_grown.Count == 0 && !_isEveryoneGrown)
            return false;

        IReadOnlyList<long> grown = _isEveryoneGrown
            ? await Open().Select(request => request.RequesterId).Distinct().ToListAsync(cancellationToken)
            : _grown;
        Forget();
        return await SettleRequestersAsync(grown, cancellationToken);
    }

    public void Forget()
    {
        _grown = [];
        _isEveryoneGrown = false;
    }

    /// <summary>Closes the open requests of the people with <paramref name="personIds" /> for items they may now read, and answers whether there were any.</summary>
    private async Task<bool> SettleRequestersAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = await Open().Where(request => personIds.Contains(request.RequesterId)).ToListAsync(cancellationToken);
        List<AccessRequest> needless = new();
        foreach (IGrouping<long, AccessRequest> asked in open.GroupBy(request => request.RequesterId))
        {
            ReadScope scope = await visibility.GetScopeOfAsync(asked.Key, cancellationToken);
            IReadOnlySet<AccessItem> readable = await visibility.ReadableAmongAsync(scope, asked.Select(request => request.Item).ToList(), cancellationToken);
            needless.AddRange(asked.Where(request => readable.Contains(request.Item)));
        }

        return await CloseAsync(needless, cancellationToken);
    }

    private IQueryable<AccessRequest> Open() => db.AccessRequests.Where(request => request.State == AccessRequestState.Open);

    /// <summary>Closes those of <paramref name="requests" /> still open as no longer needed and marks what told of them seen. Answers whether there were any.</summary>
    private async Task<bool> CloseAsync(List<AccessRequest> requests, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = requests.Where(request => request.IsOpen).ToList();
        if (open.Count == 0)
            return false;

        DateTimeOffset now = clock.GetUtcNow();
        long[] requestIds = open.Select(request => request.Id).ToArray();
        foreach (AccessRequest request in open)
            request.CloseAsNoLongerNeeded(now);

        foreach (InboxItem told in await db.InboxItems.Where(item => item.AccessRequestId != null && requestIds.Contains(item.AccessRequestId.Value) && item.SeenAt == null)
                     .ToListAsync(cancellationToken))
            told.MarkSeen(now);

        return true;
    }
}
