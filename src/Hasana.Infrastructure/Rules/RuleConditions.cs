using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Search;
using Hasana.Infrastructure.Views;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleConditions(
    HasanaDbContext db,
    ITaskFiltering filtering,
    IStaleConditions stale,
    ISearchNamer namer,
    IVisibility visibility,
    IWorkingCalendarService calendars,
    IMyTaskListing listing,
    TimeProvider clock,
    ILogger<RuleConditions> logger) : IRuleConditions
{
    /// <summary>The working calendar the first test read; null before it.</summary>
    private WorkingCalendar? _calendar;

    public async Task<ChosenRoute?> ChooseRouteAsync(Rule rule, long taskId, CancellationToken cancellationToken)
    {
        FoundRouteBase found = await FindRouteAsync(rule, new RouteReading(taskId, await visibility.GetScopeAsync(cancellationToken)), cancellationToken);
        if (found is FoundRouteBase.Gone)
            logger.LogWarning("Rule {RuleId} of {Holder} left task {TaskId} alone: its conditions cannot be read or name something that is gone", rule.Id, rule.Holder, taskId);

        return (found as FoundRouteBase.Chosen)?.Route;
    }

    public async Task<FoundRouteBase> FindRouteAsync(Rule rule, RouteReading reading, CancellationToken cancellationToken)
    {
        RuleFilters filters = RuleFilters.Of(rule);
        FilterGroup all = FilterGroup.Together(filters.All);
        await stale.MarkAsync(all, new ThingBounds(reading.TriedBy, rule.ProjectId), cancellationToken);
        if (all.AllConditions().Any(condition => RuleFilter.IsGone(condition, rule.Holder)))
            return new FoundRouteBase.Gone();

        if (filters.OnlyIf is { } onlyIf && await FindFirstMetAsync(new FiltersTried([onlyIf], rule.ProjectId, reading), cancellationToken) is null)
            return new FoundRouteBase.NotPassed();

        List<RuleAction> actions = [];
        List<RuleRouteStep> steps = [];
        List<RuleBranch> taken = [];
        while (true)
        {
            int? at = taken.Count == 0 ? null : taken[^1].Position;
            actions.AddRange(rule.ActionsIn(at));
            IReadOnlyList<RuleBranch> set = rule.BranchesIn(at);
            if (set.Count == 0)
                return new FoundRouteBase.Chosen(new ChosenRoute(taken.Count == 0 ? null : new RuleRoute(steps, false), actions, taken));

            FiltersTried tried = new(set.Select(branch => filters.OfBranches.GetValueOrDefault(branch.Position)).ToList(), rule.ProjectId, reading);
            if (await FindFirstMetAsync(tried, cancellationToken) is not { } first)
                return new FoundRouteBase.Chosen(new ChosenRoute(new RuleRoute(steps, true), actions, taken));

            steps.Add(new RuleRouteStep(first + 1, set[first].ConditionsText));
            taken.Add(set[first]);
        }
    }

    public async Task<IQueryable<TaskItem>> TasksWithinAsync(IRuleTaskBounds bounds, CancellationToken cancellationToken)
    {
        (long? projectId, long? teamId, long? personId) = bounds.Holder;
        bool canRunOnSubtasks = bounds.CanRunOnSubtasks;
        if (teamId is { } intakeTeamId)
            return db.Tasks.WaitingIn(intakeTeamId, canRunOnSubtasks);

        if (personId is { } keeperId)
        {
            IQueryable<TaskItem> listed = (await listing.QueryAsync(keeperId, cancellationToken)).Where(task => canRunOnSubtasks || task.ParentId == null);
            return bounds.CanBeSetOffByRules ? listed : listed.Where(db.IsNotGivenByRuleTo(keeperId));
        }

        IQueryable<RuleListing> listings = db.RuleListings().Where(listed => listed.ProjectId == projectId && listed.CanRunOnSubtasks == canRunOnSubtasks);
        return db.Tasks.Where(task => listings.Any(listed => listed.TaskId == task.Id));
    }

    public Task FollowAsync(FilterGroup? conditions, RuleHolder holder, CancellationToken cancellationToken) => FollowAsync(conditions is null ? [] : [conditions], holder, cancellationToken);

    public async Task FollowAsync(IReadOnlyCollection<FilterGroup> conditions, RuleHolder holder, CancellationToken cancellationToken)
    {
        FilterGroup all = Together(conditions);
        await KeepIdsAsync(all, holder, cancellationToken);
        await stale.MarkAsync(all, new ThingBounds(null, holder.ProjectId), cancellationToken);
    }

    public async Task HideAsync(IReadOnlyDictionary<long, FilterGroup> conditions, CancellationToken cancellationToken)
    {
        List<(long RuleId, FilterCondition Condition)> named = conditions.SelectMany(rule => rule.Value.AllConditions().Select(condition => (rule.Key, condition)))
            .Where(asked => asked.condition is { Field: FilterField.CustomField, CustomName: not null }).ToList();
        if (named.Count == 0)
            return;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        ILookup<long, NamedField> known = await db.ReadKnownFieldNamesAsync(scope, named.Select(asked => asked.RuleId).Distinct().ToArray(), cancellationToken);
        IReadOnlySet<NamedField> readable = await db.ReadFieldNamesAsync(scope, named.Select(asked => asked.Condition.CustomName!.ToLowerInvariant()).Distinct().ToArray(), cancellationToken);
        foreach ((long ruleId, FilterCondition condition) in named)
        {
            NamedField field = new(condition.CustomName!, condition.CustomKind ?? default);
            if (!known[ruleId].Contains(field) && !readable.Contains(field))
                condition.Hide();
        }
    }

    public async Task<int?> CountOpenAsync(RuleMatchForm wanted, CancellationToken cancellationToken)
    {
        (RuleHolder holder, FilterGroup? conditions) = (wanted.Holder, wanted.Conditions);
        FilterRules.EnforceTasks(conditions, canNameRoles: true);
        await KeepIdsAsync(conditions, holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await stale.MarkAsync(conditions, new ThingBounds(scope, holder.ProjectId), cancellationToken);
        if (conditions?.AllConditions().Any(condition => RuleFilter.IsGone(condition, holder)) == true)
            return null;

        IQueryable<TaskItem> open = (await TasksWithinAsync(wanted, cancellationToken)).Where(task => task.ClosedAt == null).Where(scope.Tasks);
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(new FilterRequest(conditions?.WithoutRoles(), scope, holder.ProjectId) { IsMarked = true }, cancellationToken);
        return await (test is null ? open : open.Where(test)).CountAsync(cancellationToken);
    }

    public async Task RequireKnownAsync(IReadOnlyCollection<FilterGroup> conditions, RuleHolder holder, CancellationToken cancellationToken)
    {
        if (conditions.Count == 0)
            return;

        FilterGroup all = Together(conditions);
        if (!holder.IsProject)
            await db.HoldFieldsNamedAsync(RuleUses.FieldNamesOf(all), cancellationToken);

        await FollowAsync(conditions, holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!holder.IsProject)
            await stale.MarkAsync(all, new ThingBounds(scope, null), cancellationToken);

        RequireKnown(new HeldConditions(holder, all), await namer.NameAsync(new SearchNameForm { Where = all }, scope, cancellationToken));
    }

    public Task FollowInTemplateAsync(FilterGroup? conditions, ProjectTemplate template, CancellationToken cancellationToken) =>
        FollowInTemplateAsync(conditions is null ? [] : [conditions], template, cancellationToken);

    public async Task FollowInTemplateAsync(IReadOnlyCollection<FilterGroup> conditions, ProjectTemplate template, CancellationToken cancellationToken)
    {
        FilterGroup all = Together(conditions);
        List<CustomField> fields = template.OwnFields();
        foreach (FilterCondition condition in all.AllConditions().Where(condition => condition.Field == FilterField.CustomField))
            KeepIds(condition, fields);

        await stale.MarkInTemplateAsync(conditions, new TemplateBounds(await visibility.GetScopeAsync(cancellationToken), template.Id), cancellationToken);
    }

    public async Task RequireKnownInTemplateAsync(IReadOnlyCollection<FilterGroup> conditions, ProjectTemplate template, CancellationToken cancellationToken)
    {
        if (conditions.Count == 0)
            return;

        FilterGroup all = Together(conditions);
        RequireKnown(new HeldConditions(RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID), all), await NameInTemplateAsync(all, template, cancellationToken));
    }

    public async Task<SearchNames> NameInTemplateAsync(FilterGroup conditions, ProjectTemplate template, CancellationToken cancellationToken)
    {
        SearchNames names = await namer.NameAsync(new SearchNameForm { Where = conditions }, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        IReadOnlyList<FilterChoice> forms = FilterChoice.FormsOf(template);
        return new SearchNames(names.Items.Select(item => item switch
        {
            { Type: FilterValueType.Section } => item.Named(template.Sections.Find(section => section.Id == item.Id)?.Name),
            { Type: FilterValueType.Project, Id: ProjectTemplate.NEW_PROJECT_ID } => item.Named(template.Name),
            { Type: FilterValueType.Form } when forms.NameOf(item.Id) is { } name => item.Named(name),
            _ => item,
        }).ToList());
    }

    /// <summary>The <paramref name="conditions" /> of several Rules as one group, to read at once; refuses with <see cref="Refusal.InvalidFilter" /> when those of one Rule cannot be run.</summary>
    private static FilterGroup Together(IReadOnlyCollection<FilterGroup> conditions)
    {
        foreach (FilterGroup group in conditions)
            FilterRules.EnforceTasks(group, canNameRoles: true);

        return FilterGroup.Together(conditions);
    }

    /// <summary>Refuses <paramref name="held" /> as <see cref="IRuleConditions.RequireKnownAsync" /> says, <paramref name="names" /> being what they name.</summary>
    private static void RequireKnown(HeldConditions held, SearchNames names)
    {
        (RuleHolder holder, FilterGroup conditions) = held;
        if (!RuleFilter.IsComplete(conditions))
            throw new RefusedException(Refusal.IncompleteRule);

        if (RuleFilter.AsksForReader(conditions) || conditions.AllConditions().Any(condition => RuleFilter.IsGone(condition, holder)) || names.Items.Any(item => item.Name is null))
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Which of the filters of <paramref name="tried" /> the task passes first, counting from 0; null for none of them.</summary>
    private async Task<int?> FindFirstMetAsync(FiltersTried tried, CancellationToken cancellationToken)
    {
        (IReadOnlyList<FilterGroup?> filters, long? projectId, (long taskId, ReadScope scope)) = tried;
        ReadScope? triedBy = tried.Reading.TriedBy;
        _calendar ??= await calendars.ReadCalendarAsync(clock, cancellationToken);
        List<IQueryable<int>> met = [];
        foreach ((int index, FilterGroup? filter) in filters.Index())
        {
            IQueryable<TaskItem> passing = db.Tasks.Where(task => task.Id == taskId);
            if (filter is not null && await filtering.CompileAsync(new FilterRequest(filter.WithoutRoles(), scope, projectId) { Calendar = _calendar, IsMarked = true, AlsoReadBy = triedBy }, cancellationToken) is { } test)
                passing = passing.Where(test);

            met.Add(passing.Select(_ => index));
        }

        return await met.Aggregate((earlier, later) => earlier.Concat(later)).OrderBy(index => index).Select(index => (int?)index).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Has the conditions of <paramref name="conditions" /> on Custom fields keep the ids of those of the project and of the options they name, and none for an Intake or a person.</summary>
    private async Task KeepIdsAsync(FilterGroup? conditions, RuleHolder holder, CancellationToken cancellationToken)
    {
        List<FilterCondition> named = conditions?.AllConditions().Where(condition => condition.Field == FilterField.CustomField).ToList() ?? [];
        if (named.Count == 0)
            return;

        if (!holder.IsProject)
        {
            named.ForEach(condition => (condition.FieldId, condition.OptionIds) = (null, null));
            return;
        }

        List<CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options).Where(field => field.ProjectId == holder.ProjectId && !field.IsOffList).ToListAsync(cancellationToken);
        foreach (FilterCondition condition in named)
            KeepIds(condition, fields);
    }

    /// <summary>Has <paramref name="condition" /> keep the ids of the Custom field among <paramref name="fields" /> and of the options it names, those it keeps already left as they are.</summary>
    private static void KeepIds(FilterCondition condition, List<CustomField> fields)
    {
        condition.FieldId ??= fields.Find(field => field.Kind == condition.CustomKind && string.Equals(field.Name, condition.CustomName, StringComparison.OrdinalIgnoreCase))?.Id;
        if (condition.CustomKind != CustomFieldKind.Dropdown || FilterFields.IsUnary(condition.Operator))
        {
            condition.OptionIds = null;
            return;
        }

        List<CustomFieldOption> options = fields.Find(field => field.Id == condition.FieldId)?.Options ?? [];
        Dictionary<string, long> ids = new();
        foreach (string value in condition.Values)
        {
            if ((condition.OptionIdOf(value) ?? options.Find(option => string.Equals(option.Name, value, StringComparison.OrdinalIgnoreCase))?.Id) is { } id)
                ids[value] = id;
        }

        condition.OptionIds = ids;
    }

    /// <summary>The filters of a Rule that one task is tried against, in order, null being one every task passes.</summary>
    /// <param name="ProjectId">The id of the project the Rule belongs to; null for any other Rule.</param>
    private readonly record struct FiltersTried(IReadOnlyList<FilterGroup?> Filters, long? ProjectId, RouteReading Reading);

    /// <summary>The conditions of a Rule of <paramref name="Holder" />.</summary>
    private readonly record struct HeldConditions(RuleHolder Holder, FilterGroup Conditions);
}
