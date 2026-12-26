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

    public async Task<bool> AreMetAsync(Rule rule, long taskId, CancellationToken cancellationToken)
    {
        if (RuleFilter.Read(rule.ConditionsText) is not { } conditions)
            return true;

        await stale.MarkAsync(conditions, new ThingBounds(null, rule.ProjectId), cancellationToken);
        if (conditions.AllConditions().Any(condition => RuleFilter.IsGone(condition, rule.Holder)))
            return LeaveAlone(rule, taskId);

        _calendar ??= await calendars.ReadCalendarAsync(clock, cancellationToken);
        FilterRequest request = new(conditions.WithoutRoles(), await visibility.GetScopeAsync(cancellationToken), rule.ProjectId) { Calendar = _calendar, IsMarked = true };
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(request, cancellationToken);
        return test is null ? LeaveAlone(rule, taskId) : await db.Tasks.Where(task => task.Id == taskId).AnyAsync(test, cancellationToken);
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

        ILookup<long, NamedField> known = await db.ReadKnownFieldNamesAsync(await visibility.GetScopeAsync(cancellationToken), named.Select(asked => asked.RuleId).Distinct().ToArray(), cancellationToken);
        foreach ((long ruleId, FilterCondition condition) in named)
        {
            if (!known[ruleId].Contains(new NamedField(condition.CustomName!, condition.CustomKind ?? default)))
                condition.Hide();
        }
    }

    public async Task<int?> CountOpenAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        (RuleHolder holder, FilterGroup? conditions, _) = wanted;
        FilterRules.EnforceTasks(conditions, canNameRoles: true);
        await KeepIdsAsync(conditions, holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await stale.MarkAsync(conditions, new ThingBounds(scope, holder.ProjectId), cancellationToken);
        if (conditions?.AllConditions().Any(condition => RuleFilter.IsGone(condition, holder)) == true)
            return null;

        IQueryable<TaskItem> open = (await OpenTasksOfAsync(wanted, cancellationToken)).Where(scope.Tasks);
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(new FilterRequest(conditions?.WithoutRoles(), scope, holder.ProjectId) { IsMarked = true }, cancellationToken);
        return await (test is null ? open : open.Where(test)).CountAsync(cancellationToken);
    }

    public async Task RequireKnownAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        if (wanted.Conditions is not { } conditions)
            return;

        if (!wanted.Holder.IsProject)
            await db.HoldFieldsNamedAsync(RuleUses.FieldNamesOf(conditions), cancellationToken);

        await FollowAsync(conditions, wanted.Holder, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!wanted.Holder.IsProject)
            await stale.MarkAsync(conditions, new ThingBounds(scope, null), cancellationToken);

        RequireKnown(new HeldConditions(wanted.Holder, conditions), await namer.NameAsync(new SearchNameForm { Where = conditions }, scope, cancellationToken));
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

    public async Task RequireKnownInTemplateAsync(FilterGroup conditions, ProjectTemplate template, CancellationToken cancellationToken) =>
        RequireKnown(new HeldConditions(RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID), conditions), await NameInTemplateAsync(conditions, template, cancellationToken));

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

        return new FilterGroup { Groups = conditions.ToList() };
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

    /// <summary>Logs that the conditions of <paramref name="rule" /> cannot be tested, and answers that the task with <paramref name="taskId" /> does not pass them.</summary>
    private bool LeaveAlone(Rule rule, long taskId)
    {
        logger.LogWarning("Rule {RuleId} of {Holder} left task {TaskId} alone: its conditions cannot be read or name something that is gone", rule.Id, rule.Holder, taskId);
        return false;
    }

    /// <summary>The open tasks a Rule of <paramref name="wanted" /> is about: those its project lists, those that wait in its Intake, or those on its person's My Tasks.</summary>
    private async Task<IQueryable<TaskItem>> OpenTasksOfAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        ((long? projectId, long? teamId, long? personId), _, bool canRunOnSubtasks) = wanted;
        if (teamId is { } intakeTeamId)
            return db.Tasks.WaitingIn(intakeTeamId, canRunOnSubtasks);

        if (personId is { } keeperId)
            return (await listing.QueryAsync(keeperId, cancellationToken)).Where(task => task.ClosedAt == null && (canRunOnSubtasks || task.ParentId == null));

        IQueryable<RuleListing> listings = db.RuleListings().Where(listing => listing.ProjectId == projectId && listing.CanRunOnSubtasks == canRunOnSubtasks);
        return db.Tasks.Where(task => task.ClosedAt == null && listings.Any(listing => listing.TaskId == task.Id));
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

    /// <summary>The conditions of a Rule of <paramref name="Holder" />.</summary>
    private readonly record struct HeldConditions(RuleHolder Holder, FilterGroup Conditions);
}
