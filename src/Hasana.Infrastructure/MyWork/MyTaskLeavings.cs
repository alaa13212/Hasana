using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskLeavings(HasanaDbContext db, IOwedAnswers owedAnswers) : IMyTaskLeavings
{
    public async Task NoteAsync(MyTaskHolderChange change, CancellationToken cancellationToken)
    {
        IQueryable<MyTaskPlace> touched = PlacesOf(change);
        List<long> keepers = await touched.Select(place => place.PersonId).Distinct().ToListAsync(cancellationToken);
        foreach (long personId in change.PersonIds.Union(keepers).Order())
            await db.HoldPersonSharedAsync(personId, cancellationToken);

        List<MyTaskPlace> places = await touched.Include(place => place.Task).ToListAsync(cancellationToken);
        foreach (IGrouping<long, MyTaskPlace> own in places.GroupBy(place => place.PersonId))
            await NoteOfAsync(own.Key, own.ToList(), cancellationToken);
    }

    /// <summary>The section places of the tasks <paramref name="change" /> names and, once it changed who is asked to act for a team, of those with an answer a team is asked for.</summary>
    private IQueryable<MyTaskPlace> PlacesOf(MyTaskHolderChange change)
    {
        long[] taskIds = [.. change.TaskIds];
        long[] deliverableIds = [.. change.DeliverableIds];
        long[] requestIds = [.. change.DecisionRequestIds];
        bool hasRerouted = change.HasRerouted;
        return db.MyTaskPlaces.Where(place => place.SectionId != null && place.Task.DeletedAt == null)
            .Where(place => taskIds.Contains(place.TaskId)
                            || db.Deliverables.Any(deliverable => deliverableIds.Contains(deliverable.Id) && deliverable.Review.TaskId == place.TaskId)
                            || db.DecisionRequests.Any(request => requestIds.Contains(request.Id) && request.TaskId == place.TaskId)
                            || (hasRerouted && (db.Deliverables.Any(deliverable => deliverable.IsAwaited && deliverable.TeamId != null && deliverable.Review.TaskId == place.TaskId)
                                                || db.DecisionRounds.Any(round => round.EndedAt == null && round.Outcome == null && round.TeamId != null && round.Request.TaskId == place.TaskId))));
    }

    private async Task NoteOfAsync(long personId, List<MyTaskPlace> places, CancellationToken cancellationToken)
    {
        long[] taskIds = places.Where(place => place.Task.AssigneeId != personId).Select(place => place.TaskId).ToArray();
        HashSet<long> owedIds = [];
        if (taskIds.Length > 0)
        {
            IQueryable<OwedAnswer> owed = await owedAnswers.QueryAsync(personId, cancellationToken);
            owedIds = (await owed.Where(answer => taskIds.Contains(answer.TaskId)).Select(answer => answer.TaskId).ToListAsync(cancellationToken)).ToHashSet();
        }

        foreach (MyTaskPlace place in places)
            place.NoteListed(place.Task.AssigneeId == personId || owedIds.Contains(place.TaskId));
    }
}
