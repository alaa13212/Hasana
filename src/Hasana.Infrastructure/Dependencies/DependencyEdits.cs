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
    public async Task<Dependency?> SetAsync(DependencyForm form, CancellationToken cancellationToken)
    {
        (DependencyEnds ends, Dependency? existing) = await ReadLinkAsync(form, cancellationToken);
        if (existing is null)
        {
            await RequireRoomAsync(ends, cancellationToken);
            Dependency added = new() { BlockingTaskId = ends.Blocking.Id, BlockedTaskId = ends.Blocked.Id, Type = form.Type };
            db.Dependencies.Add(added);
            Record(ends, new DependencyChange(DependencyEdit.Added, form.Type));
            if (form.Type == DependencyType.FinishToStart)
                await MakeWaitAsync(ends, cancellationToken);

            return added;
        }

        if (existing.Type == form.Type)
            return null;

        bool isNowFinishToStart = !existing.IsFinishToStart && form.Type == DependencyType.FinishToStart;
        existing.Type = form.Type;
        Record(ends, new DependencyChange(DependencyEdit.TypeChanged, form.Type));
        if (isNowFinishToStart)
            await MakeWaitAsync(ends, cancellationToken);

        return existing;
    }

    public async Task RemoveAsync(DependencyLinkForm form, CancellationToken cancellationToken)
    {
        (DependencyEnds ends, Dependency? existing) = await ReadLinkAsync(form, cancellationToken);
        if (existing is null)
            return;

        db.Dependencies.Remove(existing);
        Record(ends, new DependencyChange(DependencyEdit.Removed, existing.Type));
    }

    public async Task TellWaitingAsync(Dependency set, Guid? token, CancellationToken cancellationToken)
    {
        foreach (DateChange earlier in await db.DateChanges.Where(change => change.TaskId == set.BlockedTaskId && change.HeldBlockingTaskId == set.BlockingTaskId).ToListAsync(cancellationToken))
            earlier.HeldBlockingTaskId = null;

        if (await db.DateChanges.SingleOrDefaultAsync(change => change.Token == token && change.TaskId == set.BlockedTaskId && change.IsNoticeHeld, cancellationToken) is { } shift)
        {
            shift.HeldBlockingTaskId = set.BlockingTaskId;
            return;
        }

        await TellAsync(set, cancellationToken);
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
            await TellAsync(waiting, cancellationToken);
    }

    /// <summary>Tells the assignee of the blocked task that it waits on the blocking one, unless <paramref name="set" /> holds nothing up.</summary>
    private async Task TellAsync(Dependency set, CancellationToken cancellationToken)
    {
        if (!set.IsFinishToStart)
            return;

        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == set.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == set.BlockedTaskId, cancellationToken);
        if (blocking.IsClosed || blocked.IsClosed)
            return;

        bool isInConflict = await conflicts.IsInConflictAsync(set, cancellationToken);
        await notices.ProduceBlockingTaskAddedAsync(blocked, isInConflict, cancellationToken);
    }

    /// <summary>Reads both tasks, refusing unless the caller reads them and may change one of them, and the dependency the form names, if the two have it.</summary>
    private async Task<(DependencyEnds Ends, Dependency? Existing)> ReadLinkAsync(DependencyLinkForm form, CancellationToken cancellationToken)
    {
        long otherId = form.OtherTaskId!.Value;
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        TaskItem other = form.TaskId == otherId ? task : await tasks.RequireReadAsync(otherId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken) && !await tasks.CanChangeAsync(other, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);

        DependencyEnds ends = form.Direction == DependencyDirection.BlockedBy ? new DependencyEnds(other, task) : new DependencyEnds(task, other);
        Dependency? existing = await db.Dependencies.SingleOrDefaultAsync(link => link.BlockingTaskId == ends.Blocking.Id && link.BlockedTaskId == ends.Blocked.Id, cancellationToken);
        return (ends, existing);
    }

    /// <summary>Refuses a dependency that would make a circle or give either task more than the limit.</summary>
    private async Task RequireRoomAsync(DependencyEnds ends, CancellationToken cancellationToken)
    {
        Refusal? refusal = await links.CheckNewAsync(ends.Blocking.Id, ends.Blocked.Id, cancellationToken) switch
        {
            DependencyFault.Circle => Refusal.DependencyCycle,
            DependencyFault.PastLimit => Refusal.DependencyLimitReached,
            _ => null,
        };
        if (refusal is { } reason)
            throw new RefusedException(reason);
    }

    private void Record(DependencyEnds ends, DependencyChange change)
    {
        DependencyKinds kinds = DependencyKinds.Of(change.Edit);
        activity.Record(ends.Blocked, new ActivityChange(kinds.OnBlockedTask, change.Type.ToString(), ends.Blocking.Name, ends.Blocking.Id));
        activity.Record(ends.Blocking, new ActivityChange(kinds.OnBlockingTask, change.Type.ToString(), ends.Blocked.Name, ends.Blocked.Id));
    }

    /// <summary>Takes the back mark off the blocked task; nothing for a closed task of either end.</summary>
    private async Task MakeWaitAsync(DependencyEnds ends, CancellationToken cancellationToken)
    {
        if (ends.Blocking.IsClosed || ends.Blocked.IsClosed)
            return;

        await db.HoldDependenciesAsync(cancellationToken);
        await places.ForgetBackAsync(ends.Blocked, cancellationToken);
    }

    private readonly record struct DependencyChange(DependencyEdit Edit, DependencyType Type);

    private readonly record struct DependencyEnds(TaskItem Blocking, TaskItem Blocked);
}
