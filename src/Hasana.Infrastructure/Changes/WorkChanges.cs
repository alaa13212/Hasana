using Hasana.Application.LiveUpdates;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Changes;

internal sealed class WorkChanges(HasanaDbContext db, ITaskAccess tasks, IProjectAccess projects, ILiveReach reach, IMilestoneNews milestones) : IWorkChanges
{
    public Task ChangeTaskAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken) =>
        ChangeTasksAsync([taskId], async () => await decide(await tasks.FindForChangeAsync(taskId, cancellationToken)), cancellationToken);

    public Task ChangeTaskAsReaderAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken) =>
        ChangeTasksAsync([taskId], async () => await decide(await tasks.RequireReadAsync(taskId, cancellationToken)), cancellationToken);

    public Task ChangeTaskUnderParentsAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken) =>
        HoldingParentsAsync(taskId, async () => await decide(await tasks.FindForChangeAsync(taskId, cancellationToken)), cancellationToken);

    public Task ChangeTaskUnderParentsAsReaderAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken) =>
        HoldingParentsAsync(taskId, async () => await decide(await tasks.RequireReadAsync(taskId, cancellationToken)), cancellationToken);

    public Task ChangeTaskHomeAsync(HomeKey home, Func<TaskItem, Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM projects WHERE id = {home.ProjectId} FOR NO KEY UPDATE; SELECT 1 FROM tasks WHERE id = {home.TaskId} FOR NO KEY UPDATE",
            async () => await decide(await tasks.RequireReadAsync(home.TaskId, cancellationToken)), cancellationToken);

    public Task ChangeTasksAsync(long[] taskIds, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM tasks WHERE id = ANY({taskIds}) ORDER BY id FOR NO KEY UPDATE", decide, cancellationToken);

    public Task ChangeProjectsAsync(long[] projectIds, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"""
                SELECT 1 FROM projects WHERE id = ANY({projectIds}) ORDER BY id FOR NO KEY UPDATE;
                SELECT 1 FROM tasks WHERE project_id = ANY({projectIds}) OR id IN (SELECT task_id FROM task_homes WHERE project_id = ANY({projectIds})) ORDER BY id FOR NO KEY UPDATE
                """, decide, cancellationToken);

    public Task ChangeOnProjectAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(ProjectHold(projectId), decide, cancellationToken);

    public Task ChangeOnProjectsAsync(long[] projectIds, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM projects WHERE id = ANY({projectIds}) ORDER BY id FOR NO KEY UPDATE", decide, cancellationToken);

    public Task ChangeOnTeamAsync(TeamHold hold, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM teams WHERE id = {hold.TeamId} FOR NO KEY UPDATE; SELECT 1 FROM projects WHERE id = ANY({hold.ProjectIds}) ORDER BY id FOR NO KEY UPDATE", decide, cancellationToken);

    public Task ChangeTeamStandingAsync(long teamId, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM teams WHERE id = {teamId} FOR UPDATE", decide, cancellationToken);

    public Task ChangeProjectAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(ProjectHold(projectId), async () =>
        {
            await projects.RequireWorkOnProjectAsync(projectId, cancellationToken);
            await decide();
        }, cancellationToken);

    public Task ChangeProjectAsReaderAsync(long projectId, Func<Project, Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(ProjectHold(projectId), async () =>
        {
            Project project = await projects.RequireReadAsync(projectId, cancellationToken);
            db.Attach(project);
            await decide(project);
        }, cancellationToken);

    public Task ChangeOfPersonAsync(long personId, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(DbContextExtensions.PersonHold(personId), decide, cancellationToken);

    public async Task AddProjectAsync(Project project, CancellationToken cancellationToken)
    {
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task ChangeTogetherAsync(Func<Task> steps, CancellationToken cancellationToken) => db.ChangeTogetherAsync(steps);

    public Task ChangeTogetherAsync(TimeSpan maxWait, Func<Task> steps, CancellationToken cancellationToken) => db.ChangeTogetherAsync(async () =>
    {
        await db.LimitLockWaitsAsync(maxWait, cancellationToken);
        await steps();
    });

    public async Task SaveSoFarAsync(CancellationToken cancellationToken)
    {
        RequireOpenChange();
        await milestones.NoteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateInBulkAsync<T>(BulkUpdate<T> update, CancellationToken cancellationToken) where T : class
    {
        RequireOpenChange();
        await update.Rows.ExecuteUpdateAsync(update.Set, cancellationToken);
        reach.Record(db, update.Items);
    }

    public async Task DeleteInBulkAsync<T>(IQueryable<T> rows, IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) where T : class
    {
        RequireOpenChange();
        await rows.ExecuteDeleteAsync(cancellationToken);
        reach.Record(db, items);
    }

    private static FormattableString ProjectHold(long projectId) => $"SELECT 1 FROM projects WHERE id = {projectId} FOR NO KEY UPDATE";

    private void RequireOpenChange()
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Call this only from the decision of a change");
    }

    /// <summary>Runs <paramref name="decide" /> on fresh data while <paramref name="hold" /> holds its rows, and saves.</summary>
    private Task ChangeHoldingAsync(FormattableString hold, Func<Task> decide, CancellationToken cancellationToken) =>
        db.ChangeHoldingAsync(hold, async () =>
        {
            db.ChangeTracker.Clear();
            await decide();
            await milestones.NoteAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });

    private Task HoldingParentsAsync(long taskId, Func<Task> decide, CancellationToken cancellationToken) =>
        ChangeHoldingAsync($"SELECT 1 FROM tasks WHERE id = {taskId} OR id IN (SELECT ancestor_id FROM task_ancestors WHERE task_id = {taskId}) ORDER BY id FOR NO KEY UPDATE",
            decide, cancellationToken);
}
