using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Rules;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted projects.</summary>
internal sealed class ProjectDeletions(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, ILiveReach reach, ITaskOwnership ownership, ITaskRemoval removal, IRuleChecks rules, IRuleGoneNames ruleNames, IWizardAsks wizardAsks) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Project;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Where(project => project.DeletedAt != null)
            .Select(project => new { project.Id, project.Name, Within = project.Team.Name, project.DeletedBy, DeletedAt = project.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt))).ToList();
    }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long[] held = await db.ProjectsSharingTasksWith(id).ToArrayAsync(cancellationToken);
        await changes.ChangeProjectsAsync(held, async () =>
        {
            if (!await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == id && project.DeletedAt != null, cancellationToken))
                throw new RefusedException(Refusal.UnknownDeletedItem);

            await changes.UpdateInBulkAsync(new BulkUpdate<Project>(db.Projects.IgnoreQueryFilters().Where(project => project.Id == id),
                setters => setters.SetProperty(project => project.DeletedAt, (DateTimeOffset?)null).SetProperty(project => project.DeletedById, (long?)null), await reach.ProjectAccessAsync(db, id, cancellationToken)), cancellationToken);
            IQueryable<TaskHome> homes = db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == id);
            long[] listedIds = await homes.Where(home => home.Task.ParentId == null).Select(home => home.TaskId).ToArrayAsync(cancellationToken);
            long[] restoredIds = await BringBackAsync(id, listedIds, cancellationToken);
            await TakeBackOwnershipAsync(id, listedIds, cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(homes.Where(home => home.DidOwnTaskWhenProjectDeleted), setters => setters.SetProperty(home => home.DidOwnTaskWhenProjectDeleted, false), []), cancellationToken);
            await rules.QueueUsersAsync(new NamedThings(RuleThing.Project, [id]), cancellationToken);
            await rules.QueueOfProjectAsync(id, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            await db.RequireTeamsInUseAsync(await db.Projects.Where(Project.IS_IN_WORK).Where(project => project.Id == id).Select(project => project.TeamId).ToListAsync(cancellationToken), cancellationToken);
            await db.RequireOpenTasksOfTeamsInUseAsync(restoredIds, cancellationToken);
            await wizardAsks.TellRestoredAsync(restoredIds, cancellationToken);
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        long[] held = await db.ProjectsSharingTasksWith(id).ToArrayAsync(cancellationToken);
        bool isPurged = false;
        await changes.ChangeProjectsAsync(held, async () =>
        {
            List<long?> deleters = await db.Projects.IgnoreQueryFilters().Where(project => project.Id == id && project.DeletedAt != null && (target.OlderThan == null || project.DeletedAt <= target.OlderThan))
                .Select(project => project.DeletedById).ToListAsync(cancellationToken);
            isPurged = deleters.Count > 0;
            if (!isPurged)
                return;

            long[] ownedIds = await db.Tasks.IgnoreQueryFilters().Where(task => task.ProjectId == id && task.ParentId == null).Select(task => task.Id).ToArrayAsync(cancellationToken);
            await ownership.PassOnAsync(new PassOn(id, ownedIds, false, target.OlderThan is null ? null : deleters[0]), cancellationToken);
            long[] taskIds = await db.Tasks.IgnoreQueryFilters().Where(task => task.ProjectId == id).Select(task => task.Id).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(db.Rules.IgnoreQueryFilters().Where(rule => rule.ProjectId == id), [], cancellationToken);
            await removal.RemoveAsync(taskIds, cancellationToken);
            await ruleNames.KeepProjectAsync(id, cancellationToken);
            await removal.ReleaseAsync(await db.Attachments.IgnoreQueryFilters().Where(attachment => (attachment.ProjectId == id || attachment.TaskTemplate!.ProjectId == id) && attachment.StorageKey != null)
                .Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken), cancellationToken);
            await changes.DeleteInBulkAsync(db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == id), [], cancellationToken);
            await changes.DeleteInBulkAsync(db.Projects.IgnoreQueryFilters().Where(project => project.Id == id), [LiveItem.ProjectList, new LiveItem(LiveItemKind.Project, id)], cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.Projects.IgnoreQueryFilters().Where(project => project.DeletedAt <= cutOff).Select(project => project.Id).ToListAsync(cancellationToken);

    /// <summary>Brings back the listed top-level tasks that went with a project, and their subtasks, now that a project that lists them is back, and answers their ids. A subtask follows its parent and is never brought back by a home of its own.</summary>
    private async Task<long[]> BringBackAsync(long projectId, long[] listedIds, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> gone = db.Tasks.IgnoreQueryFilters().Where(task => task.DeletedWithProjectId != null
                                                                               && (listedIds.Contains(task.Id) || task.Ancestors.Any(above => listedIds.Contains(above.AncestorId))));
        long[] goneIds = await gone.Select(task => task.Id).ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(gone, TaskDeletionSetters.Clear, await reach.ReachOfTasksAsync(db, new TaskReach(projectId, goneIds), cancellationToken)), cancellationToken);
        activity.RecordAll(goneIds, new ActivityChange(ActivityKind.TaskRestored));
        return goneIds;
    }

    /// <summary>Makes the restored project the owner of the listed top-level tasks it owned before, and of those a deleted project owns; their subtasks go along.</summary>
    private async Task TakeBackOwnershipAsync(long projectId, long[] listedIds, CancellationToken cancellationToken)
    {
        long[] ownedBeforeIds = await db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId && home.DidOwnTaskWhenProjectDeleted).Select(home => home.TaskId).ToArrayAsync(cancellationToken);
        var owners = await db.Tasks.IgnoreQueryFilters().Where(task => listedIds.Contains(task.Id) && task.ProjectId != projectId
                                                                       && (ownedBeforeIds.Contains(task.Id) || db.Projects.IgnoreQueryFilters().Any(owner => owner.Id == task.ProjectId && owner.DeletedAt != null)))
            .Select(task => new { task.Id, task.ProjectId }).ToListAsync(cancellationToken);
        foreach (IGrouping<long, long> fromOwner in owners.GroupBy(owner => owner.ProjectId, owner => owner.Id))
            await ownership.HandOverAsync(new HandOver(fromOwner.Key, projectId, fromOwner.ToArray()), cancellationToken);
    }
}
