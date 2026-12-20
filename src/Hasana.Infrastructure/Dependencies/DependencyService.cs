using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IDependencyLinks links, IActivityLog activity, INoticeProducer notices, IMyTaskPlaces places, IVisibility visibility) : IDependencyService
{
    public async Task SetDependencyAsync(DependencyForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTasksAsync([form.TaskId, form.OtherTaskId!.Value], async () =>
        {
            (DependencyEnds ends, Dependency? existing) = await ReadLinkAsync(form, cancellationToken);
            if (existing is null)
            {
                await RequireRoomAsync(ends, cancellationToken);
                db.Dependencies.Add(new Dependency { BlockingTaskId = ends.Blocking.Id, BlockedTaskId = ends.Blocked.Id, Type = form.Type });
                Record(ends, new DependencyChange(DependencyEdit.Added, form.Type));
                if (form.Type == DependencyType.FinishToStart)
                    await MakeWaitAsync(ends, cancellationToken);

                return;
            }

            if (existing.Type == form.Type)
                return;

            bool isNowFinishToStart = !existing.IsFinishToStart && form.Type == DependencyType.FinishToStart;
            existing.Type = form.Type;
            Record(ends, new DependencyChange(DependencyEdit.TypeChanged, form.Type));
            if (isNowFinishToStart)
                await MakeWaitAsync(ends, cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveDependencyAsync(DependencyLinkForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTasksAsync([form.TaskId, form.OtherTaskId!.Value], async () =>
        {
            (DependencyEnds ends, Dependency? existing) = await ReadLinkAsync(form, cancellationToken);
            if (existing is null)
                return;

            db.Dependencies.Remove(existing);
            Record(ends, new DependencyChange(DependencyEdit.Removed, existing.Type));
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<SearchSuggestion>> FindLinkableAsync(LinkableQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(query.Text);
        IQueryable<TaskItem> found = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(other => other.Id != task.Id);
        if (terms.Count > 0)
            found = found.MatchingAll(other => other.NameSearchText, terms);

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await found.OrderBy(other => other.Name).ThenBy(other => other.Id).Take(LinkableQuery.MAX_COUNT)
            .Select(other => new SearchSuggestion(other.Id, other.Name, readableProjects.Contains(other.ProjectId) ? other.Project.Name : null))
            .ToListAsync(cancellationToken);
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

    /// <summary>
    ///     Takes the back mark off the blocked task and tells its assignee, unless they made the change, that it now waits on a task that
    ///     is still open; nothing for a closed task of either end.
    /// </summary>
    private async Task MakeWaitAsync(DependencyEnds ends, CancellationToken cancellationToken)
    {
        if (ends.Blocking.IsClosed || ends.Blocked.IsClosed)
            return;

        await db.HoldDependenciesAsync(cancellationToken);
        await places.ForgetBackAsync(ends.Blocked, cancellationToken);
        await notices.ProduceBlockingTaskAddedAsync(ends.Blocked, cancellationToken);
    }

    private readonly record struct DependencyChange(DependencyEdit Edit, DependencyType Type);

    private readonly record struct DependencyEnds(TaskItem Blocking, TaskItem Blocked);
}
