using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Teams;

/// <summary>
///     Produces the notices of the departures a save makes, and clears the Project owners and Goal owners they take out, whatever makes it: a membership it removes, or a person it deactivates,
///     who so leaves every team. A Goal owner is cleared too by a role, an admin's standing or a place in the team tree the save takes away. Drops the Project roles of people the save stops from reading a project.
/// </summary>
internal sealed class DepartureInterceptor(Func<INoticeProducer> notices, Func<IDepartedOwners> owners, Func<IDepartedGoalOwners> goalOwners, Func<IUnreadableRoles> roles) : SaveChangesInterceptor
{
    public static DepartureInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<INoticeProducer>, provider.GetRequiredService<IDepartedOwners>, provider.GetRequiredService<IDepartedGoalOwners>, provider.GetRequiredService<IUnreadableRoles>);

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

        departures = departures.Distinct().ToList();
        foreach (Departure departure in departures)
            await notices().ProduceDepartureAsync(departure, cancellationToken);

        if (departures.Count > 0 || deactivated.Length > 0)
            await owners().ClearAsync(departures, deactivated, cancellationToken);

        long[] reached = db.ChangeTracker.Entries<TeamMembership>()
            .Where(entry => entry.State is EntityState.Modified or EntityState.Deleted)
            .Select(entry => entry.Entity.PersonId)
            .Concat(db.ChangeTracker.Entries<Person>()
                .Where(entry => entry.State == EntityState.Modified && (entry.Property(person => person.DeactivatedAt).IsModified || entry.Property(person => person.IsWorkspaceAdmin).IsModified))
                .Select(entry => entry.Entity.Id))
            .Distinct()
            .ToArray();
        if (reached.Length > 0)
            await roles().DropAsync(role => reached.Contains(role.PersonId), cancellationToken);

        long[] moved = db.ChangeTracker.Entries<Team>()
            .Where(entry => entry.State == EntityState.Modified && entry.Property(team => team.ParentId).IsModified)
            .Select(entry => entry.Entity.Id)
            .ToArray();
        if (moved.Length > 0)
            await roles().DropAsync(role => role.Project.Visibility == ItemVisibility.Private, cancellationToken);

        if (reached.Length > 0 || moved.Length > 0)
            await goalOwners().ClearAsync(reached, moved, cancellationToken);

        return result;
    }
}
