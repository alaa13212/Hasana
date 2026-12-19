using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IDependencyLinks links, IActivityLog activity, INoticeProducer notices) : IDependencyService
{
    public async Task SetDependencyAsync(DependencyForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long otherId = form.OtherTaskId!.Value;
        await changes.ChangeTasksAsync([form.TaskId, otherId], async () =>
        {
            DependencyEnds ends = await ReadEndsAsync(new DependencyPair(form.TaskId, otherId, form.Direction), cancellationToken);
            Dependency? existing = await db.Dependencies.SingleOrDefaultAsync(link => link.BlockingTaskId == ends.Blocking.Id && link.BlockedTaskId == ends.Blocked.Id, cancellationToken);
            if (existing is null)
            {
                await RequireRoomAsync(ends, cancellationToken);
                existing = new Dependency { BlockingTaskId = ends.Blocking.Id, BlockedTaskId = ends.Blocked.Id, Type = form.Type };
                db.Dependencies.Add(existing);
                Record(ends, new DependencyChange(DependencyEdit.Added, form.Type));
                if (form.Type == DependencyType.FinishToStart)
                    await TellAssigneeAsync(ends, cancellationToken);

                return;
            }

            if (existing.Type == form.Type)
                return;

            bool isNowFinishToStart = !existing.IsFinishToStart && form.Type == DependencyType.FinishToStart;
            existing.Type = form.Type;
            Record(ends, new DependencyChange(DependencyEdit.TypeChanged, form.Type));
            if (isNowFinishToStart)
                await TellAssigneeAsync(ends, cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveDependencyAsync(RemoveDependencyForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTasksAsync([form.TaskId, form.OtherTaskId], async () =>
        {
            DependencyEnds ends = await ReadEndsAsync(new DependencyPair(form.TaskId, form.OtherTaskId, form.Direction), cancellationToken);
            Dependency? existing = await db.Dependencies.SingleOrDefaultAsync(link => link.BlockingTaskId == ends.Blocking.Id && link.BlockedTaskId == ends.Blocked.Id, cancellationToken);
            if (existing is null)
                return;

            db.Dependencies.Remove(existing);
            Record(ends, new DependencyChange(DependencyEdit.Removed, existing.Type));
        }, cancellationToken);

    /// <summary>Reads both tasks, refusing unless the caller reads them and may change one of them.</summary>
    private async Task<DependencyEnds> ReadEndsAsync(DependencyPair pair, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(pair.TaskId, cancellationToken);
        TaskItem other = pair.TaskId == pair.OtherTaskId ? task : await tasks.RequireReadAsync(pair.OtherTaskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken) && !await tasks.CanChangeAsync(other, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);

        return pair.Direction == DependencyDirection.BlockedBy ? new DependencyEnds(other, task) : new DependencyEnds(task, other);
    }

    /// <summary>Refuses a dependency that would make a circle or give either task more than the limit.</summary>
    private async Task RequireRoomAsync(DependencyEnds ends, CancellationToken cancellationToken)
    {
        if (await links.WouldCircleAsync(ends.Blocking.Id, ends.Blocked.Id, cancellationToken))
            throw new RefusedException(Refusal.DependencyCycle);

        if (await links.CountOfAsync(ends.Blocking.Id, cancellationToken) >= Dependency.MAX_PER_TASK || await links.CountOfAsync(ends.Blocked.Id, cancellationToken) >= Dependency.MAX_PER_TASK)
            throw new RefusedException(Refusal.DependencyLimitReached);
    }

    private void Record(DependencyEnds ends, DependencyChange change)
    {
        DependencyKinds kinds = DependencyKinds.Of(change.Edit);
        activity.Record(ends.Blocked, new ActivityChange(kinds.OnBlockedTask, change.Type.ToString(), ends.Blocking.Name, ends.Blocking.Id));
        activity.Record(ends.Blocking, new ActivityChange(kinds.OnBlockingTask, change.Type.ToString(), ends.Blocked.Name, ends.Blocked.Id));
    }

    /// <summary>Tells the assignee of the blocked task, unless they made the change, that it now waits on a task that is still open; nothing for a closed task of either end.</summary>
    private async Task TellAssigneeAsync(DependencyEnds ends, CancellationToken cancellationToken)
    {
        if (!ends.Blocking.IsClosed && !ends.Blocked.IsClosed)
            await notices.ProduceBlockingTaskAddedAsync(ends.Blocked, cancellationToken);
    }

    private readonly record struct DependencyChange(DependencyEdit Edit, DependencyType Type);

    private readonly record struct DependencyEnds(TaskItem Blocking, TaskItem Blocked);

    private readonly record struct DependencyPair(long TaskId, long OtherTaskId, DependencyDirection Direction);
}
