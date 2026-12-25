using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyEdits(HasanaDbContext db, ITaskAccess tasks, IDependencyLinks links, IActivityLog activity, INoticeProducer notices, IDependencyConflicts conflicts, IMyTaskPlaces places) : IDependencyEdits
{
    public async Task<IReadOnlyList<Dependency>> SetAsync(IReadOnlyCollection<DependencyForm> forms, CancellationToken cancellationToken)
    {
        if (forms.Count == 0)
            return [];

        LinkReadout read = await ReadLinksAsync(forms, cancellationToken);
        List<Dependency> candidates = forms.Where(form => read.Find(form) is null).Select(form => read.NewLink(form)).ToList();
        DependencyRoom? room = candidates.Count == 0 ? null : await links.ReadRoomAsync(candidates, cancellationToken);
        List<Dependency> set = [];
        List<Dependency> nowFinishToStart = [];
        foreach (DependencyForm form in forms)
        {
            read.RequireMayLink(form);
            Dependency? existing = read.Find(form);
            if (existing?.Type == form.Type)
                continue;

            Dependency link = existing ?? Add(read.NewLink(form), room!);
            if (existing is null)
                read.Existing.Add((link.BlockingTaskId, link.BlockedTaskId), link);

            if (form.Type == DependencyType.FinishToStart)
                nowFinishToStart.Add(link);

            link.Type = form.Type;
            Record(link, existing is null ? DependencyEdit.Added : DependencyEdit.TypeChanged);
            if (!set.Contains(link))
                set.Add(link);
        }

        await MakeWaitAsync(nowFinishToStart, cancellationToken);
        return set;
    }

    public async Task RemoveAsync(IReadOnlyCollection<DependencyLinkForm> forms, CancellationToken cancellationToken)
    {
        if (forms.Count == 0)
            return;

        LinkReadout read = await ReadLinksAsync(forms, cancellationToken);
        foreach (DependencyLinkForm form in forms)
        {
            read.RequireMayLink(form);
            if (read.Find(form) is not { } existing)
                continue;

            read.Existing.Remove((existing.BlockingTaskId, existing.BlockedTaskId));
            Record(existing, DependencyEdit.Removed);
            db.Dependencies.Remove(existing);
        }
    }

    public async Task TellWaitingAsync(IReadOnlyCollection<Dependency> set, Guid? token, CancellationToken cancellationToken)
    {
        if (set.Count == 0)
            return;

        long[] blockingIds = set.Select(link => link.BlockingTaskId).Distinct().ToArray();
        long[] blockedIds = set.Select(link => link.BlockedTaskId).Distinct().ToArray();
        List<DateChange> shifts = await db.DateChanges.Where(change => blockedIds.Contains(change.TaskId)
            && (change.HeldBlockingTaskId != null && blockingIds.Contains(change.HeldBlockingTaskId.Value) || change.Token == token && change.IsNoticeHeld)).ToListAsync(cancellationToken);
        List<Dependency> toTell = [];
        foreach (Dependency link in set)
        {
            foreach (DateChange earlier in shifts.Where(change => change.TaskId == link.BlockedTaskId && change.HeldBlockingTaskId == link.BlockingTaskId))
                earlier.HeldBlockingTaskId = null;

            if (shifts.Find(change => change.Token == token && change.TaskId == link.BlockedTaskId && change.IsNoticeHeld) is { } shift)
                shift.HeldBlockingTaskId = link.BlockingTaskId;
            else
                toTell.Add(link);
        }

        await TellAsync(toTell, cancellationToken);
    }

    public async Task TellHeldWaitingAsync(DateChange shift, CancellationToken cancellationToken)
    {
        if (shift.HeldBlockingTaskId is not { } blockingId)
            return;

        Dependency? waiting = await db.Dependencies.Include(link => link.BlockingTask).Include(link => link.BlockedTask)
            .SingleOrDefaultAsync(link => link.BlockingTaskId == blockingId && link.BlockedTaskId == shift.TaskId, cancellationToken);
        if (waiting is { IsFinishToStart: true } && (waiting.BlockingTask.IsClosed || waiting.BlockedTask.IsClosed))
            return;

        shift.HeldBlockingTaskId = null;
        if (waiting is not null)
            await TellAsync([waiting], cancellationToken);
    }

    /// <summary>Tells the assignee of the blocked task of each of <paramref name="set" />, whose tasks are loaded, that it waits on the blocking one, unless the link holds nothing up.</summary>
    private async Task TellAsync(IReadOnlyCollection<Dependency> set, CancellationToken cancellationToken)
    {
        List<Dependency> holding = set.Where(IsHolding).ToList();
        if (holding.Count > 0)
            await notices.ProduceBlockingTasksAddedAsync(holding, await conflicts.FindInConflictAsync(holding, cancellationToken), cancellationToken);
    }

    /// <summary>Whether <paramref name="link" />, whose tasks are loaded, is finish to start with both tasks open.</summary>
    private static bool IsHolding(Dependency link) => link is { IsFinishToStart: true, BlockingTask.IsClosed: false, BlockedTask.IsClosed: false };

    /// <summary>Reads the tasks the forms name, refusing unless the caller reads them all, the dependencies among them and which pairs the caller may link.</summary>
    private async Task<LinkReadout> ReadLinksAsync(IReadOnlyCollection<DependencyLinkForm> forms, CancellationToken cancellationToken)
    {
        List<TaskPair> pairs = forms.Select(PairOf).Distinct().ToList();
        long[] taskIds = pairs.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
        await tasks.RequireReadAllAsync(taskIds, cancellationToken);
        return new LinkReadout(
            await db.Tasks.Include(task => task.Project).Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken),
            await db.Dependencies.Where(link => taskIds.Contains(link.BlockingTaskId) && taskIds.Contains(link.BlockedTaskId)).ToDictionaryAsync(link => (link.BlockingTaskId, link.BlockedTaskId), cancellationToken),
            (await tasks.FindLinkableAsync(pairs, cancellationToken)).ToHashSet());
    }

    /// <summary>Adds <paramref name="link" />, refusing one that would make a circle or give either task more than the limit.</summary>
    private Dependency Add(Dependency link, DependencyRoom room)
    {
        Refusal? refusal = room.FaultOf(link) switch
        {
            DependencyFault.Circle => Refusal.DependencyCycle,
            DependencyFault.PastLimit => Refusal.DependencyLimitReached,
            _ => null,
        };
        if (refusal is { } reason)
            throw new RefusedException(reason);

        room.Add(link);
        db.Dependencies.Add(link);
        return link;
    }

    private void Record(Dependency link, DependencyEdit edit)
    {
        DependencyKinds kinds = DependencyKinds.Of(edit);
        activity.Record(link.BlockedTask, new ActivityChange(kinds.OnBlockedTask, link.Type.ToString(), link.BlockingTask.Name, link.BlockingTaskId));
        activity.Record(link.BlockingTask, new ActivityChange(kinds.OnBlockingTask, link.Type.ToString(), link.BlockedTask.Name, link.BlockedTaskId));
    }

    /// <summary>Takes the back mark off the blocked tasks of <paramref name="set" />, leaving out those with a closed task at either end.</summary>
    private async Task MakeWaitAsync(IReadOnlyCollection<Dependency> set, CancellationToken cancellationToken)
    {
        List<TaskItem> waiting = set.Where(IsHolding).Select(link => link.BlockedTask).Distinct().ToList();
        if (waiting.Count == 0)
            return;

        await db.HoldDependenciesAsync(cancellationToken);
        await places.ForgetBackAsync(waiting, cancellationToken);
    }

    private static TaskPair PairOf(DependencyLinkForm form) => new(form.TaskId, form.OtherTaskId!.Value);

    /// <summary>The tasks some forms name, the dependencies among them, by blocking and blocked task, and the pairs of them the caller may link.</summary>
    private sealed record LinkReadout(Dictionary<long, TaskItem> Tasks, Dictionary<(long BlockingId, long BlockedId), Dependency> Existing, HashSet<TaskPair> Linkable)
    {
        /// <summary>Refuses unless the caller may change one of the two tasks <paramref name="form" /> names.</summary>
        public void RequireMayLink(DependencyLinkForm form)
        {
            if (!Linkable.Contains(PairOf(form)))
                throw new RefusedException(Refusal.ProjectChangeNotAllowed);
        }

        /// <summary>The dependency <paramref name="form" /> names; null when the two tasks do not have it.</summary>
        public Dependency? Find(DependencyLinkForm form) => Existing.GetValueOrDefault(EndsOf(form));

        /// <summary>The dependency <paramref name="form" /> asks for, with its tasks.</summary>
        public Dependency NewLink(DependencyForm form)
        {
            (long blockingId, long blockedId) = EndsOf(form);
            return new Dependency { BlockingTaskId = blockingId, BlockedTaskId = blockedId, Type = form.Type, BlockingTask = Tasks[blockingId], BlockedTask = Tasks[blockedId] };
        }

        private static (long BlockingId, long BlockedId) EndsOf(DependencyLinkForm form) =>
            form.Direction == DependencyDirection.BlockedBy ? (form.OtherTaskId!.Value, form.TaskId) : (form.TaskId, form.OtherTaskId!.Value);
    }
}
