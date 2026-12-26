using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletionService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IDeletionRights rights,
    ICurrentPerson currentPerson,
    IDeletedKinds kinds,
    IPurges purges,
    ITaskOwnership ownership,
    IDependencyLinks dependencies,
    IActivityLog activity,
    IRelatedTaskLinks relatedTasks,
    ILiveReach reach,
    IAccessRequestSettling accessRequests,
    IRuleChecks rules,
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
            activity.RecordAll([taskId, .. subtaskIds], new ActivityChange(ActivityKind.TaskDeleted));
            await dependencies.RemoveOfAsync([taskId, .. subtaskIds], cancellationToken);
            await relatedTasks.RemoveAllAsync([taskId, .. subtaskIds], cancellationToken);
            await rules.QueueUsersAsync(new NamedThings(RuleThing.Task, [taskId, .. subtaskIds]), cancellationToken);
            if (task.ParentId is { } parentId)
                activity.RecordAll([parentId], new ActivityChange(ActivityKind.SubtaskDeleted, From: task.Name, TargetId: taskId));
        }, cancellationToken);

    public async Task DeleteProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        long[] held = await db.ProjectsSharingTasksWith(projectId).ToArrayAsync(cancellationToken);
        await changes.ChangeProjectsAsync(held, async () =>
        {
            Project project = await projects.RequireReadAsync(projectId, cancellationToken);
            if (!await rights.MayDeleteOwnedByAsync(project.TeamId, cancellationToken))
                throw new RefusedException(Refusal.ProjectDeleteNotAllowed);

            await accessRequests.SettleItemAsync(AccessItem.OfProject(projectId), cancellationToken);
            long me = session.RequirePersonId();
            DateTimeOffset now = clock.GetUtcNow();
            long[] ownedIds = await db.Tasks.IgnoreQueryFilters().Where(task => task.ProjectId == projectId && task.ParentId == null).Select(task => task.Id).ToArrayAsync(cancellationToken);
            await MarkOwnedAsync(projectId, ownedIds, cancellationToken);
            IReadOnlyList<long> handedIds = await ownership.PassOnAsync(new PassOn(projectId, ownedIds, true), cancellationToken);
            long[] doomedIds = ownedIds.Except(handedIds).ToArray();
            IQueryable<TaskItem> doomed = db.Tasks.Where(task => doomedIds.Contains(task.Id) || task.Ancestors.Any(above => doomedIds.Contains(above.AncestorId)));
            long[] taskIds = await doomed.Select(task => task.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(doomed,
                setters => setters.SetProperty(task => task.DeletedAt, now).SetProperty(task => task.DeletedById, me).SetProperty(task => task.DeletedWithProjectId, projectId),
                await reach.ReachOfTasksAsync(db, new TaskReach(projectId, taskIds), cancellationToken)), cancellationToken);
            activity.RecordAll(taskIds, new ActivityChange(ActivityKind.TaskDeleted));
            await dependencies.RemoveOfAsync(taskIds, cancellationToken);
            await relatedTasks.RemoveAllAsync(taskIds, cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<Project>(db.Projects.Where(item => item.Id == projectId),
                setters => setters.SetProperty(item => item.DeletedAt, now).SetProperty(item => item.DeletedById, me), await reach.ProjectAccessAsync(db, projectId, cancellationToken)), cancellationToken);
            await rules.QueueUsersOfProjectAsync(projectId, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<DeletedItem>> GetDeletedAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        List<DeletedItem> items = new();
        foreach (IDeletedKindHandler handler in kinds.All)
            items.AddRange(await handler.ReadAsync(cancellationToken));

        return items.OrderByDescending(item => item.DeletedAt).ThenBy(item => item.Kind).ThenBy(item => item.Id).ToList();
    }

    public async Task RestoreAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        await RequireAdminAsync(cancellationToken);
        await kinds.Of(form.Kind).RestoreAsync(form.Id, cancellationToken);
    }

    public async Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        await RequireAdminAsync(cancellationToken);
        await purges.PurgeAsync(form, cancellationToken);
    }

    /// <summary>Refuses with <see cref="Refusal.NotWorkspaceAdmin" /> anyone but a workspace admin, and every Agent.</summary>
    private async Task RequireAdminAsync(CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
    }

    /// <summary>Marks the project's homes of the tasks it owns as the owner's, unless another project's home of the task already is, so that the first owner gets the task back last.</summary>
    private async Task MarkOwnedAsync(long projectId, long[] ownedIds, CancellationToken cancellationToken)
    {
        long[] markedIds = await db.TaskHomes.IgnoreQueryFilters().Where(home => ownedIds.Contains(home.TaskId) && home.DidOwnTaskWhenProjectDeleted).Select(home => home.TaskId).ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId && ownedIds.Contains(home.TaskId) && !markedIds.Contains(home.TaskId)),
            setters => setters.SetProperty(home => home.DidOwnTaskWhenProjectDeleted, true), []), cancellationToken);
    }
}
