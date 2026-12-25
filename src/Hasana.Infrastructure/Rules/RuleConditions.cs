using System.Linq.Expressions;
using Hasana.Application.Calendar;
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
        if (conditions.AllConditions().Any(RuleFilter.IsGone))
            return LeaveAlone(rule, taskId);

        _calendar ??= await calendars.ReadCalendarAsync(clock, cancellationToken);
        FilterRequest request = new(conditions, await visibility.GetScopeAsync(cancellationToken), rule.ProjectId) { Calendar = _calendar, IsMarked = true };
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(request, cancellationToken);
        return test is null ? LeaveAlone(rule, taskId) : await db.Tasks.Where(task => task.Id == taskId).AnyAsync(test, cancellationToken);
    }

    public Task FollowAsync(FilterGroup? conditions, long projectId, CancellationToken cancellationToken) => FollowAsync(conditions is null ? [] : [conditions], projectId, cancellationToken);

    public async Task FollowAsync(IReadOnlyCollection<FilterGroup> conditions, long projectId, CancellationToken cancellationToken)
    {
        FilterGroup all = Together(conditions);
        await KeepIdsAsync(all, projectId, cancellationToken);
        await stale.MarkAsync(all, new ThingBounds(null, projectId), cancellationToken);
    }

    public async Task<int?> CountOpenAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        (long projectId, FilterGroup? conditions, bool canRunOnSubtasks) = wanted;
        Enforce(conditions);
        await KeepIdsAsync(conditions, projectId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await stale.MarkAsync(conditions, new ThingBounds(scope, projectId), cancellationToken);
        if (conditions?.AllConditions().Any(RuleFilter.IsGone) == true)
            return null;

        IQueryable<RuleListing> listings = db.RuleListings().Where(listing => listing.ProjectId == projectId && listing.CanRunOnSubtasks == canRunOnSubtasks);
        IQueryable<TaskItem> open = db.Tasks.Where(scope.Tasks).Where(task => task.ClosedAt == null && listings.Any(listing => listing.TaskId == task.Id));
        Expression<Func<TaskItem, bool>>? test = await filtering.CompileAsync(new FilterRequest(conditions, scope, projectId) { IsMarked = true }, cancellationToken);
        return await (test is null ? open : open.Where(test)).CountAsync(cancellationToken);
    }

    public async Task RequireKnownAsync(ConditionsWanted wanted, CancellationToken cancellationToken)
    {
        if (wanted.Conditions is not { } conditions)
            return;

        await FollowAsync(conditions, wanted.ProjectId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        RequireKnown(conditions, await namer.NameAsync(new SearchNameForm { Where = conditions }, scope, cancellationToken));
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
        RequireKnown(conditions, await NameInTemplateAsync(conditions, template, cancellationToken));

    public async Task<SearchNames> NameInTemplateAsync(FilterGroup conditions, ProjectTemplate template, CancellationToken cancellationToken)
    {
        SearchNames names = await namer.NameAsync(new SearchNameForm { Where = conditions }, await visibility.GetScopeAsync(cancellationToken), cancellationToken);
        return new SearchNames(names.Items.Select(item => item switch
        {
            { Type: FilterValueType.Section } => item.Named(template.Sections.Find(section => section.Id == item.Id)?.Name),
            { Type: FilterValueType.Project, Id: ProjectTemplate.NEW_PROJECT_ID } => item.Named(template.Name),
            _ => item,
        }).ToList());
    }

    /// <summary>The <paramref name="conditions" /> of several Rules as one group, to read at once; refuses with <see cref="Refusal.InvalidFilter" /> when those of one Rule cannot be run.</summary>
    private static FilterGroup Together(IReadOnlyCollection<FilterGroup> conditions)
    {
        foreach (FilterGroup group in conditions)
            Enforce(group);

        return new FilterGroup { Groups = conditions.ToList() };
    }

    /// <summary>Refuses with <see cref="Refusal.InvalidFilter" /> conditions <see cref="RuleFilter.IsValid" /> turns down.</summary>
    private static void Enforce(FilterGroup? conditions)
    {
        if (conditions is not null && !RuleFilter.IsValid(conditions))
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Refuses <paramref name="conditions" /> as <see cref="IRuleConditions.RequireKnownAsync" /> says, <paramref name="names" /> being what they name.</summary>
    private static void RequireKnown(FilterGroup conditions, SearchNames names)
    {
        if (!RuleFilter.IsComplete(conditions))
            throw new RefusedException(Refusal.IncompleteRule);

        if (RuleFilter.AsksForReader(conditions) || conditions.AllConditions().Any(RuleFilter.IsGone) || names.Items.Any(item => item.Name is null))
            throw new RefusedException(Refusal.InvalidFilter);
    }

    /// <summary>Logs that the conditions of <paramref name="rule" /> cannot be tested, and answers that the task with <paramref name="taskId" /> does not pass them.</summary>
    private bool LeaveAlone(Rule rule, long taskId)
    {
        logger.LogWarning("Rule {RuleId} of project {ProjectId} left task {TaskId} alone: its conditions cannot be read or name something that is gone", rule.Id, rule.ProjectId, taskId);
        return false;
    }

    /// <summary>Has the conditions of <paramref name="conditions" /> on Custom fields keep the ids of those of the project and of the options they name.</summary>
    private async Task KeepIdsAsync(FilterGroup? conditions, long projectId, CancellationToken cancellationToken)
    {
        List<FilterCondition> named = conditions?.AllConditions().Where(condition => condition.Field == FilterField.CustomField).ToList() ?? [];
        if (named.Count == 0)
            return;

        List<CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options).Where(field => field.ProjectId == projectId && !field.IsOffList).ToListAsync(cancellationToken);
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
}
