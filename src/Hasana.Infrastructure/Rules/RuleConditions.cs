using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Visibility;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleConditions(HasanaDbContext db, ITaskFiltering filtering, ISearchNamer namer, IVisibility visibility) : IRuleConditions
{
    public async Task<bool> AreMetAsync(Rule rule, long taskId, CancellationToken cancellationToken)
    {
        if (rule.ConditionsText is null)
            return true;

        if (FilterAddress.Read(rule.ConditionsText) is not { } conditions)
            return false;

        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(new FilterRequest(conditions, await visibility.GetScopeAsync(cancellationToken), rule.ProjectId), cancellationToken);
        return test is not null && conditions.AllConditions().All(condition => !condition.IsUnavailable)
                                && await db.Tasks.Where(task => task.Id == taskId).AnyAsync(test, cancellationToken);
    }

    public async Task<int> CountOpenAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        (long projectId, FilterGroup? conditions, bool canRunOnSubtasks) = wanted;
        FilterRules.EnforceTasks(conditions);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskListing> listings = db.TaskListings();
        IQueryable<TaskItem> open = db.Tasks.Where(scope.Tasks).Where(task => task.ClosedAt == null
                                                                              && (db.TaskHomes.Any(home => home.TaskId == task.Id && home.ProjectId == projectId)
                                                                                  || canRunOnSubtasks && listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == projectId)));
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(new FilterRequest(conditions, scope, projectId), cancellationToken);
        if (conditions is not null && conditions.AllConditions().Any(condition => condition.IsUnavailable))
            return 0;

        return await (test is null ? open : open.Where(test)).CountAsync(cancellationToken);
    }

    public async Task RequireKnownAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        if (wanted.Conditions is not { } conditions)
            return;

        FilterRules.EnforceTasks(conditions);
        if (!RuleFilter.IsComplete(conditions))
            throw new RefusedException(Refusal.IncompleteRule);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await filtering.CompileAsync(new FilterRequest(conditions, scope, wanted.ProjectId), cancellationToken);
        SearchNames names = await namer.NameAsync(new SearchNameForm { Where = conditions }, scope, cancellationToken);
        if (RuleFilter.AsksForReader(conditions) || conditions.AllConditions().Any(condition => condition.IsUnavailable) || names.Items.Any(item => item.Name is null))
            throw new RefusedException(Refusal.InvalidFilter);
    }
}
