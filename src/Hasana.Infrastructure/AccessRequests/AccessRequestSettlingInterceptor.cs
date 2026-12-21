using Hasana.Domain.AccessRequests;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Closes the open Access requests a save lets their requesters read, whatever makes it: a team membership it adds or changes, a workspace admin it names or a
///     team it moves. Runs once the save is written, so the requesters' standing reads as it now is, and saves the closing itself.
/// </summary>
internal sealed class AccessRequestSettlingInterceptor(Func<IAccessRequestSettling> settling) : SaveChangesInterceptor
{
    private IReadOnlyList<long> _grown = [];
    private bool _isEveryoneGrown;

    public static AccessRequestSettlingInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IAccessRequestSettling>);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        _grown = db.ChangeTracker.Entries<TeamMembership>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity.PersonId)
            .Concat(db.ChangeTracker.Entries<Person>()
                .Where(entry => entry.State == EntityState.Modified && entry.Entity.IsWorkspaceAdmin && entry.Property(person => person.IsWorkspaceAdmin).IsModified)
                .Select(entry => entry.Entity.Id))
            .Distinct()
            .ToList();
        _isEveryoneGrown = db.ChangeTracker.Entries<Team>().Any(entry => entry.State == EntityState.Modified && entry.Property(team => team.ParentId).IsModified);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (_grown.Count == 0 && !_isEveryoneGrown)
            return result;

        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        IReadOnlyList<long> grown = _isEveryoneGrown
            ? await db.AccessRequests.Where(request => request.State == AccessRequestState.Open).Select(request => request.RequesterId).Distinct().ToListAsync(cancellationToken)
            : _grown;
        _grown = [];
        _isEveryoneGrown = false;
        await settling().SettleRequestersAsync(grown.ToList(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _grown = [];
        _isEveryoneGrown = false;
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
