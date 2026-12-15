using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletionService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IDeletionRights rights,
    IDeletedList list,
    IRestores restores,
    IPurges purges,
    IActivityLog activity,
    ILiveReach reach,
    ICurrentSession session,
    TimeProvider clock) : IDeletionService
{
    public async Task DeleteTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            if (!await rights.MayDeleteTaskAsync(task, cancellationToken))
                throw new RefusedException(Refusal.TaskDeleteNotAllowed);

            long me = session.RequirePersonId();
            DateTimeOffset now = clock.GetUtcNow();
            task.Delete(me, now);
            IQueryable<TaskItem> subtasks = db.Tasks.Where(item => item.Ancestors.Any(above => above.AncestorId == taskId));
            long[] subtaskIds = await subtasks.Select(item => item.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(subtasks,
                setters => setters.SetProperty(item => item.DeletedAt, now).SetProperty(item => item.DeletedById, me).SetProperty(item => item.DeletedWithTaskId, taskId),
                await reach.ReachOfTasksAsync(db, new TaskReach(task.ProjectId, [taskId, .. subtaskIds]), cancellationToken)), cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.TaskDeleted));
            if (task.ParentId is { } parentId)
            {
                TaskItem parent = await db.Tasks.SingleAsync(item => item.Id == parentId, cancellationToken);
                activity.Record(parent, new ActivityChange(ActivityKind.SubtaskDeleted, From: task.Name, TargetId: task.Id));
            }
        }, cancellationToken);

    public async Task DeleteProjectAsync(long projectId, CancellationToken cancellationToken) =>
        await changes.ChangeProjectsAsync([projectId], async () =>
        {
            Project project = await projects.RequireReadAsync(projectId, cancellationToken);
            if (!await rights.MayDeleteProjectAsync(project, cancellationToken))
                throw new RefusedException(Refusal.ProjectDeleteNotAllowed);

            long me = session.RequirePersonId();
            DateTimeOffset now = clock.GetUtcNow();
            long[] ownedIds = await db.Tasks.Where(task => task.ProjectId == projectId && task.ParentId == null).Select(task => task.Id).ToArrayAsync(cancellationToken);
            Dictionary<long, long> handOvers = await NextOwnersAsync(projectId, ownedIds, cancellationToken);
            long[] doomedIds = ownedIds.Where(id => !handOvers.ContainsKey(id)).ToArray();
            foreach (IGrouping<long, KeyValuePair<long, long>> toProject in handOvers.GroupBy(handOver => handOver.Value))
                await HandOverAsync(new Transfer(projectId, toProject.Key, toProject.Select(handOver => handOver.Key).ToArray()), cancellationToken);

            IQueryable<TaskItem> doomed = db.Tasks.Where(task => doomedIds.Contains(task.Id) || task.Ancestors.Any(above => doomedIds.Contains(above.AncestorId)));
            long[] taskIds = await doomed.Select(task => task.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(doomed,
                setters => setters.SetProperty(task => task.DeletedAt, now).SetProperty(task => task.DeletedById, me).SetProperty(task => task.DeletedWithProjectId, projectId),
                await reach.ReachOfTasksAsync(db, new TaskReach(projectId, taskIds), cancellationToken)), cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<Project>(db.Projects.Where(item => item.Id == projectId),
                setters => setters.SetProperty(item => item.DeletedAt, now).SetProperty(item => item.DeletedById, me), reach.ProjectAccess(projectId)), cancellationToken);
        }, cancellationToken);

    public async Task<IReadOnlyList<DeletedItem>> GetDeletedAsync(CancellationToken cancellationToken)
    {
        await RequireAdminAsync(cancellationToken);
        return await list.ReadAsync(cancellationToken);
    }

    public async Task RestoreAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        await RequireAdminAsync(cancellationToken);
        await restores.RestoreAsync(form, cancellationToken);
    }

    public async Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        await RequireAdminAsync(cancellationToken);
        await purges.PurgeAsync(form, cancellationToken);
    }

    private async Task RequireAdminAsync(CancellationToken cancellationToken)
    {
        if (!await rights.IsAdminAsync(cancellationToken))
            throw new RefusedException(Refusal.NotWorkspaceAdmin);
    }

    /// <summary>For each of the project's tasks that another project lists, the lowest-numbered such project, which takes the task over.</summary>
    private async Task<Dictionary<long, long>> NextOwnersAsync(long projectId, long[] taskIds, CancellationToken cancellationToken)
    {
        var others = await db.TaskHomes.Where(home => taskIds.Contains(home.TaskId) && home.ProjectId != projectId)
            .Select(home => new { home.TaskId, home.ProjectId }).ToListAsync(cancellationToken);
        return others.GroupBy(home => home.TaskId).ToDictionary(group => group.Key, group => group.Min(home => home.ProjectId));
    }

    /// <summary>Makes the project that takes over the owner of the tasks and their subtasks, marking their homes in the project they leave.</summary>
    private async Task HandOverAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        long[] taskIds = transfer.TaskIds;
        IQueryable<TaskItem> affected = db.Tasks.Where(task => taskIds.Contains(task.Id) || task.Ancestors.Any(above => taskIds.Contains(above.AncestorId)));
        long[] affectedIds = await affected.Select(task => task.Id).ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(affected, setters => setters.SetProperty(task => task.ProjectId, transfer.ToProjectId),
            reach.HandOver(new HandOverReach(transfer.FromProjectId, transfer.ToProjectId, affectedIds))), cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(db.TaskHomes.Where(home => home.ProjectId == transfer.FromProjectId && taskIds.Contains(home.TaskId)),
            setters => setters.SetProperty(home => home.DidOwnTaskWhenProjectDeleted, true), []), cancellationToken);
    }

    /// <summary>Tasks that pass from one project to the one that takes them over.</summary>
    private readonly record struct Transfer(long FromProjectId, long ToProjectId, long[] TaskIds);
}
