using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IRelatedTaskLinks links, IVisibility visibility) : IRelatedTaskService
{
    public async Task RelateAsync(RelateTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long otherId = form.RelatedId!.Value;
        await changes.ChangeTasksAsync([form.TaskId, otherId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            TaskItem other = await tasks.RequireReadAsync(otherId, cancellationToken);
            if (!await tasks.CanChangeAsync(task, cancellationToken) && !await tasks.CanChangeAsync(other, cancellationToken))
                throw new RefusedException(Refusal.RelatedTaskChangeNotAllowed);

            if (await links.CheckAsync(task.Id, other.Id, cancellationToken) is { } refusal)
                throw new RefusedException(refusal);

            await links.RelateAsync(task.Id, other.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task UnrelateAsync(UnrelateTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        long? otherId = await db.RelatedTasks.Where(link => link.Id == form.LinkId && link.TaskId == form.TaskId).Select(link => (long?)link.RelatedId).SingleOrDefaultAsync(cancellationToken);
        if (otherId is null)
            return;

        await changes.ChangeTasksAsync([form.TaskId, otherId.Value], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            if (!await tasks.CanChangeAsync(task, cancellationToken) && !await MayChangeReadableAsync(otherId.Value, cancellationToken))
                throw new RefusedException(Refusal.RelatedTaskChangeNotAllowed);

            await links.UnrelateAsync(task.Id, otherId.Value, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<SearchSuggestion>> FindRelatableAsync(RelatableQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> kin = db.TaskAncestors.Where(above => above.TaskId == task.Id).Select(above => above.AncestorId)
            .Concat(db.TaskAncestors.Where(above => above.AncestorId == task.Id).Select(above => above.TaskId));
        IQueryable<long> related = db.RelatedTasks.Where(link => link.TaskId == task.Id).Select(link => link.RelatedId);
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await db.Tasks.AsNoTracking().ReadableNamed(scope, query.Text).Where(other => other.Id != task.Id && !kin.Contains(other.Id) && !related.Contains(other.Id))
            .OrderBy(other => other.Name).ThenBy(other => other.Id).Take(RelatableQuery.MAX_COUNT)
            .Select(other => new SearchSuggestion(other.Id, other.Name, readableProjects.Contains(other.ProjectId) ? other.Project.Name : null))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Whether the caller may read the task with <paramref name="taskId" /> and change it.</summary>
    private async Task<bool> MayChangeReadableAsync(long taskId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        TaskItem? task = await db.Tasks.Include(item => item.Project).Where(scope.Tasks).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        return task is not null && await tasks.CanChangeAsync(task, cancellationToken);
    }
}
