using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Rules;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTrialService(HasanaDbContext db, IRuleAccess access, IRuleConditions conditions, IRuleExpectedItems expected, IVisibility visibility) : IRuleTrialService
{
    public async Task<IReadOnlyList<SearchSuggestion>> FindTasksAsync(RuleTaskQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        await access.RequireChangeAsync(query.Holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> found = (await conditions.TasksWithinAsync(query, cancellationToken)).AsNoTracking().Where(scope.Tasks);
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(query.Text);
        if (terms.Count > 0)
            found = found.MatchingAll(task => task.NameSearchText, terms);

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await found.OrderBy(task => task.ClosedAt != null).ThenByDescending(task => task.Id).Take(RuleTaskQuery.MAX_COUNT)
            .Select(SearchSuggestion.FromTaskIn(readableProjects)).ToListAsync(cancellationToken);
    }

    public async Task<RuleTrial> FindRouteAsync(RuleTrialForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        (long taskId, RuleForm rule) = (form.TaskId, form.Rule);
        RuleHolder holder = rule.Holder;
        await access.RequireChangeAsync(holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!await db.Tasks.Where(scope.Tasks).AnyAsync(task => task.Id == taskId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTask);

        if (!await (await conditions.TasksWithinAsync(rule, cancellationToken)).AnyAsync(task => task.Id == taskId, cancellationToken))
            return RuleTrial.Without(RuleTrialOutcome.NotAbout);

        if (rule.ConditionedParts().Any(part => !part.HasCompleteConditions))
            return RuleTrial.Without(RuleTrialOutcome.Unfinished);

        IReadOnlyList<FilterGroup> filters = rule.AllConditions();
        if (filters.SelectMany(filter => filter.AllConditions()).Any(condition => condition.IsHidden))
            return RuleTrial.Without(RuleTrialOutcome.Hidden);

        if (filters.Any(RuleFilter.AsksForReader))
            throw new RefusedException(Refusal.InvalidFilter);

        await conditions.FollowAsync(filters, holder, cancellationToken);
        RouteReading reading = new(taskId, await ReadScopeOfRuleAsync(form, cancellationToken) ?? scope) { TriedBy = scope };
        return await conditions.FindRouteAsync(rule.ToRuleWithoutActions(), reading, cancellationToken) switch
        {
            FoundRouteBase.Chosen { Route: var route } => RuleTrial.Of(route.Taken, route.Route)
                .Adding(await expected.TryAsync(taskId, rule.ExpectedOnRoute(route.Taken.Select(branch => branch.Id).ToHashSet()), cancellationToken)),
            FoundRouteBase.Gone => RuleTrial.Without(RuleTrialOutcome.Gone),
            _ => RuleTrial.Without(RuleTrialOutcome.NotPassed),
        };
    }

    /// <summary>What the Rule of <paramref name="form" /> may read when it runs on the task; null for one of a person, who reads for it.</summary>
    private async Task<ReadScope?> ReadScopeOfRuleAsync(RuleTrialForm form, CancellationToken cancellationToken)
    {
        RuleHolder holder = form.Rule.Holder;
        if (holder.IsPerson)
            return null;

        long owningTeamId = holder.TeamId ?? await db.Projects.Where(project => project.Id == holder.ProjectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
        return await visibility.GetScopeOfAsync(SystemActor.StandingOfRule(holder, owningTeamId), holder.IsIntake ? [form.TaskId] : [], cancellationToken);
    }
}
