using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Teams;

/// <summary>
///     Produces the notices of the departures a save makes, whatever makes it: a membership it removes, or a person it deactivates,
///     who so leaves every team. It sees only tracked changes, so memberships are never removed by a bulk delete.
/// </summary>
internal sealed class DepartureInterceptor(Func<INoticeProducer> notices) : SaveChangesInterceptor
{
    public static DepartureInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<INoticeProducer>);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        List<Departure> departures = db.ChangeTracker.Entries<TeamMembership>()
            .Where(entry => entry.State == EntityState.Deleted)
            .Select(entry => new Departure(entry.Entity.PersonId, entry.Entity.TeamId))
            .ToList();
        long[] deactivated = db.ChangeTracker.Entries<Person>()
            .Where(entry => entry.State == EntityState.Modified && entry.Entity.IsDeactivated && entry.Property(person => person.DeactivatedAt).OriginalValue is null)
            .Select(entry => entry.Entity.Id)
            .ToArray();
        if (deactivated.Length > 0)
        {
            departures.AddRange(await db.TeamMemberships.Where(membership => deactivated.Contains(membership.PersonId))
                .Select(membership => new Departure(membership.PersonId, membership.TeamId))
                .ToListAsync(cancellationToken));
        }

        foreach (Departure departure in departures.Distinct())
            await notices().ProduceDepartureAsync(departure, cancellationToken);

        return result;
    }
}
