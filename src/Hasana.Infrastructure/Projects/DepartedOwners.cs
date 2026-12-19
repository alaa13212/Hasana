using Hasana.Application.LiveUpdates;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class DepartedOwners(HasanaDbContext db, IWorkChanges changes, IProjectActivityLog activity) : IDepartedOwners
{
    /// <remarks>The projects are held before they are read, so an owner named meanwhile is neither cleared nor recorded as cleared.</remarks>
    public async Task ClearAsync(IReadOnlyList<Departure> departures, IReadOnlyList<long> deactivatedIds, CancellationToken cancellationToken)
    {
        long[] personIds = departures.Select(departure => departure.PersonId).Concat(deactivatedIds).Distinct().ToArray();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE owner_id = ANY({personIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        List<OwnedProject> owned = await db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Where(project => project.OwnerId != null && personIds.Contains(project.OwnerId.Value))
            .Select(project => new OwnedProject(project.Id, project.TeamId, project.OwnerId!.Value))
            .ToListAsync(cancellationToken);
        if (owned.Count == 0)
            return;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.Where(membership => personIds.Contains(membership.PersonId)).ToListAsync(cancellationToken);
        memberships.AddRange(db.ChangeTracker.Entries<TeamMembership>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity));
        foreach (IGrouping<long, OwnedProject> ofOwner in owned.GroupBy(project => project.OwnerId))
        {
            long ownerId = ofOwner.Key;
            long[] left = departures.Where(departure => departure.PersonId == ownerId).Select(departure => departure.TeamId).ToArray();
            TeamMembership[] kept = memberships.Where(membership => membership.PersonId == ownerId && !left.Contains(membership.TeamId)).ToArray();
            long[] cleared = ofOwner
                .Where(project => deactivatedIds.Contains(ownerId)
                                  || (tree.SelfAndAbove(project.TeamId).Intersect(left).Any() && !Project.CanBeOwner(tree.RightsIn(project.TeamId, kept))))
                .Select(project => project.Id)
                .ToArray();
            if (cleared.Length == 0)
                continue;

            foreach (long projectId in cleared)
                activity.Record(projectId, new ProjectActivityChange(ProjectActivityKind.OwnerChanged) { FromOwnerId = ownerId, FallbackActorId = ownerId });

            await changes.UpdateInBulkAsync(
                new BulkUpdate<Project>(db.Projects.IgnoreQueryFilters().Where(project => cleared.Contains(project.Id) && project.OwnerId == ownerId),
                    setters => setters.SetProperty(project => project.OwnerId, (long?)null),
                    cleared.Select(id => new LiveItem(LiveItemKind.Project, id)).ToList()), cancellationToken);
        }
    }

    private readonly record struct OwnedProject(long Id, long TeamId, long OwnerId);
}
