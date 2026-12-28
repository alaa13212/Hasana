using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskLeavings(HasanaDbContext db, IOwedAnswers owedAnswers, IMyTaskPlaces places, IRuleTriggers rules) : IMyTaskLeavings
{
    /// <summary>What the saves begun and not yet noted change: one save, and those that an interceptor makes once it is written.</summary>
    private MyTaskHolderChange _change = new();

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        _change.Add(db.ChangeTracker);
        await ReadTasksAsync(_change.TaskOfDeliverable,
            ids => db.Deliverables.Where(deliverable => ids.Contains(deliverable.Id)).Select(deliverable => new KeyValuePair<long, long>(deliverable.Id, deliverable.Review.TaskId)), cancellationToken);
        await ReadTasksAsync(_change.TaskOfDecisionRequest,
            ids => db.DecisionRequests.Where(request => ids.Contains(request.Id)).Select(request => new KeyValuePair<long, long>(request.Id, request.TaskId)), cancellationToken);
        long[] teamIds = await ReadReroutedTeamsAsync(_change, cancellationToken);
        foreach ((long teamId, long[] routers) in await db.ReadRoutersAsync(teamIds, exceptPersonId: null, cancellationToken))
            _change.RoutersBefore.TryAdd(teamId, routers);
    }

    public async Task<bool> NoteAsync(CancellationToken cancellationToken)
    {
        if (_change.IsEmpty)
            return false;

        MyTaskHolderChange change = _change;
        _change = new MyTaskHolderChange();
        return await NoteAsync(change, cancellationToken);
    }

    public void Forget() => _change = new MyTaskHolderChange();

    /// <summary>Notes what <paramref name="change" /> did to people's My Tasks, and answers whether that changed a place.</summary>
    private async Task<bool> NoteAsync(MyTaskHolderChange change, CancellationToken cancellationToken)
    {
        long[] taskIds = change.AllTaskIds;
        long[] teamIds = change.RoutersBefore.Keys.Union(change.Asked.Select(asked => asked.TeamId).OfType<long>()).ToArray();
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(teamIds, exceptPersonId: null, cancellationToken);
        Rerouting rerouting = new(change.RoutersBefore, routers);
        List<long> keepers = await db.MyTaskPlaces.Where(place => place.SectionId != null && taskIds.Contains(place.TaskId)).Select(place => place.PersonId).Distinct().ToListAsync(cancellationToken);
        long[] touched = [.. keepers.Union(rerouting.PersonIds).Union(change.Asked.SelectMany(asked => asked.PeopleIn(routers)))];
        if (change.PersonIds.Count == 0 && touched.Length == 0 && change.NewAsks.Count == 0)
            return false;

        await db.HoldPeopleSharedAsync(change.PersonIds.Union(touched).ToArray(), cancellationToken);

        IReadOnlyList<WaitingAnswer> answers = await owedAnswers.ReadWaitingAsync(taskIds, rerouting.TeamIds, cancellationToken);
        long[] otherTeamIds = answers.Select(answer => answer.TeamId).OfType<long>().Except(routers.Keys).ToArray();
        foreach ((long teamId, long[] ofTeam) in await db.ReadRoutersAsync(otherTeamIds, exceptPersonId: null, cancellationToken))
            routers[teamId] = ofTeam;

        WaitingAnswers waiting = new(answers, routers);
        bool hasChanged = await NotePlacesAsync(change, new Readings(rerouting, waiting), cancellationToken);
        List<(long PersonId, long TaskId)> rerouted = answers.SelectMany(answer => rerouting.JoinedIn(answer.TeamId), (answer, personId) => (personId, answer.TaskId)).ToList();
        IEnumerable<(long PersonId, long TaskId)> asked = change.Asked.SelectMany(asked => asked.PeopleIn(routers), (asked, personId) => (personId, change.TaskOf(asked) ?? 0));
        foreach (IGrouping<long, long> arrived in rerouted.Concat(asked).Distinct().Where(arrival => waiting.IsOwed(arrival.PersonId, arrival.TaskId)).GroupBy(arrival => arrival.PersonId, arrival => arrival.TaskId))
        {
            await places.PutAskedOnTopAsync(arrived.Key, waiting.LastAskedFirst(arrived), cancellationToken);
            hasChanged = true;
        }

        rules.NoteAsked(rerouted.Where(arrival => waiting.IsOwed(arrival.PersonId, arrival.TaskId)).Select(arrival => new NewlyAsked(arrival.PersonId, arrival.TaskId))
            .Concat(waiting.NewlyAskedBy(change.NewAsks)).Where(arrival => !change.UndoneTaskIds.Contains(arrival.TaskId)).ToHashSet());
        return hasChanged;
    }

    /// <summary>Fills in the task of each item in <paramref name="taskOf" /> that has none yet, as <paramref name="read" /> reads them.</summary>
    private static async Task ReadTasksAsync(Dictionary<long, long?> taskOf, Func<long[], IQueryable<KeyValuePair<long, long>>> read, CancellationToken cancellationToken)
    {
        long[] unread = taskOf.Where(item => item.Value is null).Select(item => item.Key).ToArray();
        if (unread.Length == 0)
            return;

        foreach ((long id, long taskId) in await read(unread).ToListAsync(cancellationToken))
            taskOf[id] = taskId;
    }

    /// <summary>The ids of the teams for which <paramref name="change" /> may change who is asked to act.</summary>
    private async Task<long[]> ReadReroutedTeamsAsync(MyTaskHolderChange change, CancellationToken cancellationToken)
    {
        HashSet<long> dispatched = [.. change.RedispatchedTeamIds];
        HashSet<long> led = [.. change.ReledTeamIds];
        if (change.SwitchedPersonIds.Count > 0)
        {
            foreach (TeamMembership seat in await db.TeamMemberships.AsNoTracking()
                         .Where(seat => change.SwitchedPersonIds.Contains(seat.PersonId) && TeamRoutingExtensions.ADDRESSED_ROLES.Contains(seat.Role)).ToListAsync(cancellationToken))
                (seat.Role == TeamRole.Lead ? led : dispatched).Add(seat.TeamId);
        }

        if (led.Count == 0)
            return [.. dispatched];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        return led.SelectMany(tree.SelfAndBelow).Union(dispatched).ToArray();
    }

    /// <summary>Notes on the section places of the tasks <paramref name="change" /> names, and on those of the people it reroutes, whether the task is on that person's My Tasks. Answers whether that changed any.</summary>
    private async Task<bool> NotePlacesAsync(MyTaskHolderChange change, Readings read, CancellationToken cancellationToken)
    {
        long[] taskIds = change.AllTaskIds;
        long[] waitingIds = read.Waiting.All.Select(answer => answer.TaskId).Distinct().ToArray();
        long[] personIds = [.. read.Rerouting.PersonIds];
        List<MyTaskPlace> touched = await db.MyTaskPlaces.Include(place => place.Task)
            .Where(place => place.SectionId != null && place.Task.DeletedAt == null)
            .Where(place => taskIds.Contains(place.TaskId) || (personIds.Contains(place.PersonId) && waitingIds.Contains(place.TaskId)))
            .ToListAsync(cancellationToken);
        foreach (MyTaskPlace place in touched)
        {
            if (place.Task.AssigneeId == place.PersonId || read.Waiting.IsOwed(place.PersonId, place.TaskId))
                place.NoteListed();
            else
                place.NoteLeft(change.UndoTokens.TryGetValue(place.TaskId, out Guid token) ? token : null);
        }

        return touched.Exists(place => db.Entry(place).State == EntityState.Modified);
    }

    /// <summary>What was read once the saves were written.</summary>
    private readonly record struct Readings(Rerouting Rerouting, WaitingAnswers Waiting);
}
