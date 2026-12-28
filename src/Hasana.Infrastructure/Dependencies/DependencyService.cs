using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Dependencies;

internal sealed class DependencyService(HasanaDbContext db, IWorkChanges changes, IDateShifts shifts, ITaskAccess tasks, IDependencyEdits edits, IVisibility visibility) : IDependencyService
{
    public async Task<DateChangeResult> SetDependencyAsync(DependencyForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long[] taskIds = new[] { form.TaskId, form.OtherTaskId!.Value }.Distinct().ToArray();
        await tasks.RequireReadAllAsync(taskIds, cancellationToken);
        DateChangeResult result = DateChangeResult.NONE;
        await shifts.ChangeWithDependentsAsync(new ShiftRoots(taskIds, () => Task.FromResult(true)), async downstream =>
        {
            result = DateChangeResult.NONE;
            if (await edits.SetAsync([form], cancellationToken) is not { Count: > 0 } links)
                return;

            ShiftCause cause = new(shifts.IssueTicket(form.IsNoticeHeld), downstream) { Links = links };
            result = (await shifts.ShiftAsync(cause, cancellationToken)).ToResult(cause.Ticket);
            await edits.TellWaitingAsync(links, cause.Ticket?.Token, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public async Task RemoveDependencyAsync(DependencyLinkForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTasksAsync([form.TaskId, form.OtherTaskId!.Value], () => edits.RemoveAsync([form], cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<SearchSuggestion>> FindLinkableAsync(LinkableQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(query.Text);
        IQueryable<TaskItem> found = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(other => other.Id != task.Id);
        if (terms.Count > 0)
            found = found.MatchingAll(other => other.NameSearchText, terms);

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await found.OrderBy(other => other.Name).ThenBy(other => other.Id).Take(LinkableQuery.MAX_COUNT)
            .Select(SearchSuggestion.FromTaskIn(readableProjects))
            .ToListAsync(cancellationToken);
    }
}
