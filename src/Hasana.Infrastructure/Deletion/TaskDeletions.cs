using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted tasks.</summary>
internal sealed class TaskDeletions(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, ILiveReach reach, ITaskRemoval removal, IDeletedContainers containers, IRuleChecks rules, IWizardAsks wizardAsks) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Task;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Tasks.DeletedOnTheirOwn().AsNoTracking()
            .Select(task => new
            {
                task.Id,
                task.ProjectId,
                task.Name,
                Within = task.Parent != null ? task.Parent.Name : task.Project.Name,
                task.DeletedBy,
                DeletedAt = task.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync(rows.Select(row => row.Id).ToArray(), cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt) { DeletedWithin = lookup.OfTask(new TaskPlace(row.Id, row.ProjectId), false) })).ToList();
    }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long[] held = await db.Tasks.IgnoreQueryFilters().Where(task => task.Id == id || task.DeletedWithTaskId == id).Select(task => task.Id)
            .Concat(db.TaskAncestors.Where(above => above.TaskId == id).Select(above => above.AncestorId)).ToArrayAsync(cancellationToken);
        await changes.ChangeTasksAsync(held, async () =>
        {
            TaskItem task = await db.Tasks.DeletedOnTheirOwn().SingleOrDefaultAsync(item => item.Id == id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            if (await IsWithinDeletedAsync(task, cancellationToken))
                throw new RefusedException(Refusal.DeletedWithin);

            task.Restore();
            IQueryable<TaskItem> subtasks = db.Tasks.IgnoreQueryFilters().Where(item => item.DeletedWithTaskId == id);
            long[] subtaskIds = await subtasks.Select(item => item.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(subtasks, TaskDeletionSetters.Clear, await reach.ReachOfTasksAsync(db, new TaskReach(task.ProjectId, [id, .. subtaskIds]), cancellationToken)), cancellationToken);
            activity.RecordAll([id, .. subtaskIds], new ActivityChange(ActivityKind.TaskRestored));
            if (task.ParentId is { } parentId)
                activity.RecordAll([parentId], new ActivityChange(ActivityKind.SubtaskRestored, To: task.Name, TargetId: id));

            await rules.QueueUsersAsync(new NamedThings(RuleThing.Task, [id, .. subtaskIds]), cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            await db.RequireOpenTasksOfTeamsInUseAsync([id, .. subtaskIds], cancellationToken);
            await wizardAsks.TellRestoredAsync([id, .. subtaskIds], cancellationToken);
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long[] ids = await db.Tasks.IgnoreQueryFilters().Where(task => task.Id == target.Id || task.Ancestors.Any(above => above.AncestorId == target.Id)).Select(task => task.Id).ToArrayAsync(cancellationToken);
        bool isPurged = false;
        await changes.ChangeTasksAsync(ids, async () =>
        {
            isPurged = await db.Tasks.DeletedOnTheirOwn().AnyAsync(task => task.Id == target.Id && (target.OlderThan == null || task.DeletedAt <= target.OlderThan), cancellationToken);
            if (isPurged)
                await removal.RemoveAsync(ids, cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.Tasks.DeletedOnTheirOwn().Where(task => task.DeletedAt <= cutOff).Select(task => task.Id).ToListAsync(cancellationToken);

    private async Task<bool> IsWithinDeletedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == task.ProjectId && project.DeletedAt != null, cancellationToken))
            return true;

        return task.ParentId is { } parentId && await db.Tasks.IgnoreQueryFilters().AnyAsync(parent => parent.Id == parentId && parent.DeletedAt != null, cancellationToken);
    }
}
